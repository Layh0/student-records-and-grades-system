#!/usr/bin/env bash
# Проверка развёртывания через Docker Compose на чистом окружении:
# сборка образа API, запуск, автоматическое создание таблиц, обработка недоступности базы,
# сохранение данных после перезапуска контейнеров.
# Запуск из корня репозитория: bash scripts/check-docker.sh
# Журнал сохраняется в artifacts/docker-check.log
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p artifacts

API="http://127.0.0.1:${API_PORT:-5080}"

step() {
  echo
  echo "=== $* ==="
}

wait_api() {
  for attempt in $(seq 1 60); do
    if curl -fsS --max-time 5 "$API/health" >/dev/null 2>&1; then
      echo "API готов, попытка $attempt"
      return 0
    fi
    sleep 2
  done
  echo "API не ответил за 120 секунд"
  docker compose logs
  return 1
}

field() {
  python3 -c "import json, sys; print(json.load(sys.stdin)['$1'])"
}

post() {
  curl -fsS -X POST "$API$1" -H 'Content-Type: application/json' -d "$2"
}

status() {
  curl -s -o /dev/null --max-time 30 -w '%{http_code}' "$@"
}

main() {
  step "Версии"
  docker --version
  docker compose version

  step "Файл окружения"
  if [ ! -f .env ]; then
    cp .env.example .env
    echo ".env создан из .env.example"
  fi

  step "docker compose up --build"
  docker compose up --build -d --wait
  docker compose ps

  step "Готовность API и базы"
  wait_api
  curl -fsS "$API/health"
  echo

  step "Таблицы созданы автоматически"
  docker compose exec -T db sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "\dt" -c "SELECT version FROM schema_migrations ORDER BY version"'

  step "Порты опубликованы только на 127.0.0.1"
  docker compose port api 8080
  docker compose port db 5432
  docker compose port api 8080 | grep -q '^127\.0\.0\.1:'
  docker compose port db 5432 | grep -q '^127\.0\.0\.1:'

  step "Создание данных через API"
  group=$(post /api/groups '{"name":"ИС-21"}' | field id)
  subject=$(post /api/subjects '{"name":"Математика"}' | field id)
  student=$(post /api/students "{\"fullName\":\"Иван Петров\",\"groupId\":\"$group\"}" | field id)
  post "/api/students/$student/grades" "{\"subjectId\":\"$subject\",\"value\":5}"
  echo
  curl -fsS "$API/api/students/$student/average"
  echo

  step "Ошибка ввода возвращает 400 в едином формате"
  code=$(status -X POST "$API/api/students/$student/grades" -H 'Content-Type: application/json' -d "{\"subjectId\":\"$subject\",\"value\":6}")
  echo "HTTP $code"
  [ "$code" = "400" ]
  curl -s -X POST "$API/api/students/$student/grades" -H 'Content-Type: application/json' -d "{\"subjectId\":\"$subject\",\"value\":6}"
  echo

  step "База остановлена: API отвечает 503 и не завершается"
  docker compose stop db
  code=$(status "$API/api/students")
  echo "HTTP $code"
  [ "$code" = "503" ]
  curl -s --max-time 30 "$API/api/students"
  echo
  docker compose start db
  wait_api

  step "Перезапуск контейнеров: данные сохраняются"
  docker compose down
  docker compose up -d --wait
  wait_api
  curl -fsS "$API/api/students" | tee artifacts/students-after-restart.json
  echo
  grep -q "Иван Петров" artifacts/students-after-restart.json
  average=$(curl -fsS "$API/api/students/$student/average" | python3 -c "import json, sys; print(float(json.load(sys.stdin)['average']))")
  echo "Средний балл после перезапуска: $average"
  [ "$average" = "5.0" ]

  step "Журнал API"
  docker compose logs --no-color api | tail -n 30

  step "Остановка"
  docker compose down
  echo
  echo "ПРОВЕРКА ПРОЙДЕНА"
}

main 2>&1 | tee artifacts/docker-check.log
