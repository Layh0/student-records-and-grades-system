<#
.SYNOPSIS
    Функциональная проверка WPF-клиента на Windows.

.DESCRIPTION
    Запускает API и клиент, заполняет базу исходными данными, выполняет основные пользовательские
    сценарии через UI Automation, снимает скриншоты окна и записывает протокол проверки.
    Используется в GitHub Actions и вручную на компьютере с Windows.

    Перед запуском задайте строку подключения:
      $env:ConnectionStrings__Default = "Host=localhost;Database=student_records;Username=postgres;Password=<пароль>"
    База должна быть пустой: сценарий рассчитывает на собственные исходные данные.

.EXAMPLE
    ./scripts/ui-check.ps1 -ClientExe "student-records-and-grades-system/bin/Release/net9.0-windows/student-records-and-grades-system.exe" -ApiDll "StudentRecords.Api/bin/Release/net9.0/StudentRecords.Api.dll"
#>
param(
    [Parameter(Mandatory = $true)][string]$ClientExe,
    [Parameter(Mandatory = $true)][string]$ApiDll,
    [string]$ApiUrl = 'http://localhost:5080',
    [string]$OutDir = 'artifacts/ui'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;

public static class NativeWindow
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left; public int Top; public int Right; public int Bottom; }

    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr handle, int x, int y, int width, int height, bool repaint);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr handle, int command);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr handle, out Rect rect);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr handle, int attribute, out Rect rect, int size);

    public static Rect VisibleBounds(IntPtr handle)
    {
        Rect rect;
        if (DwmGetWindowAttribute(handle, 9, out rect, Marshal.SizeOf(typeof(Rect))) != 0)
            GetWindowRect(handle, out rect);
        return rect;
    }
}
'@

$AE = [System.Windows.Automation.AutomationElement]
$Scope = [System.Windows.Automation.TreeScope]
$Type = [System.Windows.Automation.ControlType]
$ListItem = $Type::ListItem
$DataItem = $Type::DataItem
$TextElement = $Type::Text
$ButtonElement = $Type::Button

$ClientExe = (Resolve-Path $ClientExe).Path
$ApiDll = (Resolve-Path $ApiDll).Path
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path
$LogFile = Join-Path $OutDir 'ui-check.log'
Set-Content -Path $LogFile -Value '' -Encoding UTF8

$script:Results = New-Object System.Collections.ArrayList
$script:Api = $null
$script:Client = $null
$script:Window = $null

function Write-Log([string]$message) {
    $line = '{0:HH:mm:ss} {1}' -f (Get-Date), $message
    Write-Host $line
    Add-Content -Path $LogFile -Value $line -Encoding UTF8
}

# Выполняет шаг сценария и записывает результат. Ошибка шага не останавливает остальные шаги.
function Test-Step([string]$id, [string]$title, [scriptblock]$body) {
    $outcome = 'PASS'
    $details = ''
    try { Clear-Dialogs } catch { }
    try {
        $details = [string](& $body)
    }
    catch {
        $outcome = 'FAIL'
        $details = $_.Exception.Message
    }
    [void]$script:Results.Add([pscustomobject]@{ Id = $id; Title = $title; Outcome = $outcome; Details = $details })
    Write-Log ("[{0}] {1} {2}: {3}" -f $outcome, $id, $title, $details)
}

function Assert-That([bool]$condition, [string]$message) {
    if (-not $condition) { throw $message }
}

function Wait-Until([scriptblock]$condition, [int]$timeoutSeconds = 20, [string]$what = 'условие') {
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        try { if (& $condition) { return } } catch { }
        Start-Sleep -Milliseconds 300
    }
    throw "Не дождались за $timeoutSeconds с: $what"
}

# ---------- API ----------

function Invoke-Api([string]$method, [string]$path, $body = $null) {
    $parameters = @{ Method = $method; Uri = "$ApiUrl$path"; TimeoutSec = 30 }
    if ($null -ne $body) {
        $parameters.ContentType = 'application/json; charset=utf-8'
        $parameters.Body = [System.Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json -Compress))
    }
    Invoke-RestMethod @parameters
}

function Test-ApiReady {
    try { (Invoke-Api 'Get' '/health').status -eq 'ok' } catch { $false }
}

function Start-Api {
    $apiLog = Join-Path $OutDir 'api.log'
    $script:Api = Start-Process -FilePath 'dotnet' -ArgumentList "`"$ApiDll`"" -WorkingDirectory (Split-Path $ApiDll) `
        -RedirectStandardOutput $apiLog -RedirectStandardError (Join-Path $OutDir 'api-errors.log') -PassThru -WindowStyle Hidden
    Wait-Until { Test-ApiReady } 90 'готовность API'
    Write-Log "API запущен, процесс $($script:Api.Id)"
}

function Stop-Api {
    if ($script:Api -and -not $script:Api.HasExited) {
        Stop-Process -Id $script:Api.Id -Force
        $script:Api.WaitForExit(10000) | Out-Null
    }
    Write-Log 'API остановлен'
}

# ---------- UI Automation ----------

function Find-ById($parent, [string]$id, [int]$timeoutSeconds = 15) {
    $condition = New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id)
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)
    do {
        $element = $parent.FindFirst($Scope::Descendants, $condition)
        if ($element) { return $element }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    throw "Элемент $id не найден"
}

# Возвращает элементы по одному: результат всегда оборачивается в @( ) на стороне вызова.
function Find-All($parent, $controlType) {
    $condition = New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, $controlType)
    foreach ($element in $parent.FindAll($Scope::Descendants, $condition)) { $element }
}

function Get-ElementText($element) {
    $texts = New-Object System.Collections.ArrayList
    [void]$texts.Add([string]$element.Current.Name)
    foreach ($child in @(Find-All $element $TextElement)) { [void]$texts.Add([string]$child.Current.Name) }
    $texts -join ' | '
}

# Подпись записи списка в том виде, в каком её видит пользователь.
function Get-DisplayText($element) {
    $text = Get-ElementText $element
    if ($text -match 'DisplayName = (.+?) \}') { return $Matches[1] }
    if ($text -match 'Label = (.+?) \}') { return $Matches[1] }
    $text
}

function Get-Label([string]$id) {
    [string](Find-ById $script:Window $id).Current.Name
}

function Get-Number([string]$id) {
    (Get-Label $id).Replace(',', '.')
}

function Set-Text([string]$id, [string]$text) {
    $element = Find-ById $script:Window $id
    $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($text)
}

function Invoke-Button([string]$id) {
    $element = Find-ById $script:Window $id
    Assert-That $element.Current.IsEnabled "Кнопка $id недоступна"
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Test-Enabled([string]$id) {
    [bool](Find-ById $script:Window $id).Current.IsEnabled
}

function Select-Element($element) {
    $element.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
}

function Select-Tab([string]$id) {
    Select-Element (Find-ById $script:Window $id)
    Start-Sleep -Milliseconds 800
}

function Get-Items([string]$id, $controlType = $null) {
    if ($null -eq $controlType) { $controlType = $ListItem }
    Find-All (Find-ById $script:Window $id) $controlType
}

function Get-ItemCount([string]$id, $controlType = $null) {
    @(Get-Items $id $controlType).Count
}

function Get-FirstItem([string]$id, $controlType = $null) {
    $items = @(Get-Items $id $controlType)
    Assert-That ($items.Count -gt 0) "Список $id пуст"
    $items[0]
}

function Select-InList([string]$id, [string]$text, $controlType = $null) {
    foreach ($item in @(Get-Items $id $controlType)) {
        if ((Get-ElementText $item) -like "*$text*") {
            Select-Element $item
            return
        }
    }
    throw "В списке $id нет записи '$text'"
}

function Select-InCombo([string]$id, [string]$text) {
    $combo = Find-ById $script:Window $id
    $expand = $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $expand.Expand()
    Start-Sleep -Milliseconds 500
    $found = $false
    foreach ($item in @(Find-All $combo $ListItem)) {
        if ((Get-ElementText $item) -like "*$text*") {
            Select-Element $item
            $found = $true
            break
        }
    }
    try { $expand.Collapse() } catch { }
    Start-Sleep -Milliseconds 300
    Assert-That $found "В списке $id нет значения '$text'"
}

function Get-Selection([string]$id) {
    $element = Find-ById $script:Window $id
    $selection = $element.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
    foreach ($item in $selection) { Get-ElementText $item }
}

function Test-Visible([string]$id) {
    $condition = New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id)
    $element = $script:Window.FindFirst($Scope::Descendants, $condition)
    if (-not $element) { return $false }
    -not $element.Current.IsOffscreen
}

# Диалог MessageBox: возвращает его текст и нажимает кнопку. $button: 'yes', 'no' или 'ok'.
function Close-Dialog([string]$button, [int]$timeoutSeconds = 10) {
    $classCondition = New-Object System.Windows.Automation.PropertyCondition($AE::ClassNameProperty, '#32770')
    $dialog = $null
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)
    do {
        $dialog = $script:Window.FindFirst($Scope::Descendants, $classCondition)
        if (-not $dialog) {
            foreach ($candidate in $AE::RootElement.FindAll($Scope::Children, $classCondition)) {
                if ($candidate.Current.ProcessId -eq $script:Client.Id) { $dialog = $candidate }
            }
        }
        if ($dialog) { break }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    Assert-That ($null -ne $dialog) 'Диалог подтверждения не появился'

    $text = (@(Find-All $dialog $TextElement) | ForEach-Object { $_.Current.Name }) -join ' '
    $buttons = @()
    foreach ($candidate in $dialog.FindAll($Scope::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, $ButtonElement)))) { $buttons += $candidate }
    $target = $null
    $wanted = @{ yes = '6'; no = '7' }[$button]
    foreach ($candidate in $buttons) {
        if ($wanted -and $candidate.Current.AutomationId -eq $wanted) { $target = $candidate }
    }
    if (-not $target -and $buttons.Count -gt 0) { $target = $buttons[0] }
    Assert-That ($null -ne $target) 'В диалоге нет кнопок'
    $target.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 500
    $text
}

# Закрывает диалоги, оставшиеся после неудачного шага, чтобы они не блокировали следующие шаги.
function Clear-Dialogs {
    if (-not $script:Window -or -not $script:Client -or $script:Client.HasExited) { return }
    for ($index = 0; $index -lt 3; $index++) {
        try { $text = Close-Dialog 'no' 1 } catch { return }
        Write-Log "Закрыт оставшийся диалог: $text"
    }
}

# ---------- Окно и скриншоты ----------

function Start-Client {
    $env:STUDENT_API_URL = "$ApiUrl/"
    $script:Client = Start-Process -FilePath $ClientExe -PassThru
    Wait-Until { $script:Client.Refresh(); $script:Client.MainWindowHandle -ne [IntPtr]::Zero } 60 'появление окна клиента'
    $script:Window = $AE::FromHandle($script:Client.MainWindowHandle)
    Write-Log "Клиент запущен, процесс $($script:Client.Id)"
}

function Stop-Client {
    if ($script:Client -and -not $script:Client.HasExited) {
        $script:Client.CloseMainWindow() | Out-Null
        if (-not $script:Client.WaitForExit(5000)) { Stop-Process -Id $script:Client.Id -Force }
    }
    $script:Window = $null
}

function Set-WindowSize([int]$width, [int]$height) {
    $handle = $script:Client.MainWindowHandle
    [NativeWindow]::ShowWindow($handle, 9) | Out-Null
    [NativeWindow]::MoveWindow($handle, 0, 0, $width, $height, $true) | Out-Null
    [NativeWindow]::SetForegroundWindow($handle) | Out-Null
    Start-Sleep -Milliseconds 700
}

function Save-Screenshot([string]$name) {
    $handle = $script:Client.MainWindowHandle
    [NativeWindow]::SetForegroundWindow($handle) | Out-Null
    Start-Sleep -Milliseconds 600
    $rect = [NativeWindow]::VisibleBounds($handle)
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    $bitmap = New-Object System.Drawing.Bitmap($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($rect.Left, $rect.Top, 0, 0, $bitmap.Size)
    $path = Join-Path $OutDir "$name.png"
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose()
    $bitmap.Dispose()
    Write-Log "Скриншот: $name.png ($width x $height)"
}

function Get-StudentCount {
    Get-ItemCount 'StudentsList'
}

# ---------- Подготовка ----------

Write-Log "Windows: $([System.Environment]::OSVersion.VersionString)"
Write-Log "dotnet: $(dotnet --version)"
try {
    Set-DisplayResolution -Width 1920 -Height 1080 -Force | Out-Null
}
catch {
    Write-Log "Разрешение экрана не изменено: $($_.Exception.Message)"
}
$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
Write-Log "Экран: $($screen.Width) x $($screen.Height)"
$windowWidth = [Math]::Min(1240, $screen.Width)
$windowHeight = [Math]::Min(800, $screen.Height - 40)

Start-Api

Write-Log 'Исходные данные'
$is21 = Invoke-Api 'Post' '/api/groups' @{ name = 'ИС-21' }
$is22 = Invoke-Api 'Post' '/api/groups' @{ name = 'ИС-22' }
$math = Invoke-Api 'Post' '/api/subjects' @{ name = 'Математика' }
$physics = Invoke-Api 'Post' '/api/subjects' @{ name = 'Физика' }
$history = Invoke-Api 'Post' '/api/subjects' @{ name = 'История' }
$ivan = Invoke-Api 'Post' '/api/students' @{ fullName = 'Иван Петров'; groupId = $is21.id }
$maria = Invoke-Api 'Post' '/api/students' @{ fullName = 'Мария Соколова'; groupId = $is21.id }
$oleg = Invoke-Api 'Post' '/api/students' @{ fullName = 'Олег Новиков'; groupId = $is21.id }
$anna = Invoke-Api 'Post' '/api/students' @{ fullName = 'Анна Белова'; groupId = $is22.id }
function Add-Grade($student, $subject, [int]$value, [bool]$isRetake = $false) {
    Invoke-Api 'Post' "/api/students/$($student.id)/grades" @{ subjectId = $subject.id; value = $value; isRetake = $isRetake } | Out-Null
}
Add-Grade $ivan $math 5
Add-Grade $ivan $math 4
Add-Grade $ivan $physics 3
Add-Grade $maria $math 2
Add-Grade $maria $physics 4
Add-Grade $maria $math 4 $true
Add-Grade $anna $physics 2
Add-Grade $anna $history 5

# ---------- Сценарии ----------

Test-Step 'UI-01' 'Запуск клиента и загрузка списка студентов' {
    Start-Client
    Set-WindowSize $windowWidth $windowHeight
    Wait-Until { (Get-StudentCount) -eq 4 } 30 'четыре студента в списке'
    "в списке 4 студента; строка состояния: $(Get-Label 'StatusText')"
}

Test-Step 'UI-02' 'Без выбранного студента добавление оценки заблокировано' {
    Select-Tab 'GradesTab'
    Wait-Until { (Get-Label 'GradesStateText') -like '*Выберите студента*' } 15 'подсказка о выборе студента'
    Assert-That (-not (Test-Enabled 'AddGradeButton')) 'Кнопка добавления оценки доступна без студента'
    Assert-That (@(Get-Selection 'GradeInput').Count -eq 0) 'Оценка выбрана по умолчанию'
    Save-Screenshot 'app-grades-no-student'
    Select-Tab 'StudentsTab'
    'кнопка «Добавить оценку» недоступна, оценка по умолчанию не выбрана'
}

Test-Step 'UI-03' 'Однофамильцы в одной группе различимы в списке' {
    # Повторное добавление тех же ФИО и группы возможно не раньше чем через 5 секунд.
    Start-Sleep -Seconds 6
    $twin = Invoke-Api 'Post' '/api/students' @{ fullName = 'Иван Петров'; groupId = $is21.id }
    Invoke-Button 'RefreshButton'
    Wait-Until { (Get-StudentCount) -eq 5 } 20 'пять студентов в списке'
    $labels = @(Get-Items 'StudentsList' | ForEach-Object { Get-DisplayText $_ } | Where-Object { $_ -like '*Иван Петров*' })
    Assert-That ($labels.Count -eq 2) "Ожидались две записи «Иван Петров», найдено $($labels.Count)"
    Assert-That ($labels[0] -ne $labels[1]) 'Подписи однофамильцев совпадают'
    "подписи: $($labels -join '; ')"
}

Test-Step 'UI-04' 'Выбор студента показывает его успеваемость' {
    Select-InList 'StudentsList' "№ $($ivan.recordNumber)"
    Wait-Until { (Get-Number 'AverageText') -eq '4.00' } 15 'средний балл 4.00'
    Save-Screenshot 'app-students'
    "средний балл $(Get-Label 'AverageText'); $(Get-Label 'GradesCountText')"
}

Test-Step 'UI-05' 'Поиск по ФИО' {
    Set-Text 'SearchInput' 'соколова'
    Wait-Until { (Get-StudentCount) -eq 1 } 15 'один студент после поиска'
    $found = Get-DisplayText (Get-FirstItem 'StudentsList')
    Assert-That ($found -like '*Мария Соколова*') "Найден не тот студент: $found"
    Set-Text 'SearchInput' 'нет такого'
    Wait-Until { (Get-Label 'ListStateText') -like '*не найдены*' } 15 'сообщение о пустом результате'
    Set-Text 'SearchInput' ''
    Wait-Until { (Get-StudentCount) -eq 5 } 15 'полный список после очистки поиска'
    'по строке «соколова» найден один студент; для отсутствующей строки показано сообщение'
}

Test-Step 'UI-06' 'Отбор по учебной группе' {
    Select-InCombo 'GroupFilter' 'ИС-22'
    Wait-Until { (Get-StudentCount) -eq 1 } 15 'один студент группы ИС-22'
    Select-InCombo 'GroupFilter' 'Все группы'
    Wait-Until { (Get-StudentCount) -eq 5 } 15 'полный список'
    'в группе ИС-22 один студент, после сброса отбора - пять'
}

Test-Step 'UI-07' 'Добавление студента и его автоматический выбор' {
    if (Test-Enabled 'NewStudentButton') { Invoke-Button 'NewStudentButton'; Start-Sleep -Milliseconds 700 }
    Set-Text 'StudentNameInput' 'Пётр Иванов'
    Select-InCombo 'StudentGroupInput' 'ИС-22'
    Invoke-Button 'AddStudentButton'
    Wait-Until { (Get-StudentCount) -eq 6 } 20 'шесть студентов в списке'
    $selected = @(Get-Selection 'StudentsList')
    Assert-That ($selected.Count -eq 1 -and $selected[0] -like '*Пётр Иванов*') "Новый студент не выбран: $($selected -join '; ')"
    Wait-Until { (Get-Label 'SelectedNameText') -eq 'Пётр Иванов' } 15 'карточка нового студента'
    "выбран: $(Get-Label 'SelectedNameText'), $(Get-Label 'SelectedGroupText')"
}

Test-Step 'UI-08' 'Пустое ФИО отклоняется с понятным сообщением' {
    Invoke-Button 'NewStudentButton'
    Start-Sleep -Milliseconds 700
    Set-Text 'StudentNameInput' '   '
    Select-InCombo 'StudentGroupInput' 'ИС-21'
    Invoke-Button 'AddStudentButton'
    $message = Close-Dialog 'ok'
    Assert-That ($message -like '*ФИО*') "Неожиданное сообщение: $message"
    Assert-That ((Get-StudentCount) -eq 6) 'Количество студентов изменилось'
    "сообщение: $message"
}

Test-Step 'UI-09' 'Изменение ФИО и группы студента' {
    Select-InList 'StudentsList' 'Пётр Иванов'
    Wait-Until { (Get-Label 'SelectedNameText') -eq 'Пётр Иванов' } 15 'карточка студента'
    Set-Text 'StudentNameInput' 'Пётр Иванов-Смирнов'
    Select-InCombo 'StudentGroupInput' 'ИС-21'
    Invoke-Button 'SaveStudentButton'
    Wait-Until { (Get-Label 'SelectedGroupText') -like '*ИС-21*' -and (Get-Label 'SelectedNameText') -eq 'Пётр Иванов-Смирнов' } 20 'обновлённая карточка'
    "после сохранения: $(Get-Label 'SelectedNameText'), $(Get-Label 'SelectedGroupText')"
}

Test-Step 'UI-10' 'Переход к оценкам выбранного студента' {
    Invoke-Button 'OpenGradesButton'
    Wait-Until { @(Get-Selection 'GradeStudentInput') -like '*Пётр Иванов-Смирнов*' } 20 'студент выбран в разделе оценок'
    Assert-That (Test-Enabled 'AddGradeButton') 'Кнопка добавления оценки недоступна'
    Wait-Until { (Get-Label 'GradesStateText') -like '*нет оценок*' } 15 'сообщение об отсутствии оценок'
    "состояние: $(Get-Label 'GradesStateText')"
}

Test-Step 'UI-11' 'Оценка без выбранного значения не добавляется' {
    Select-InCombo 'SubjectInput' 'Физика'
    Invoke-Button 'AddGradeButton'
    $message = Close-Dialog 'ok'
    Assert-That ($message -like '*от 2 до 5*') "Неожиданное сообщение: $message"
    "сообщение: $message"
}

Test-Step 'UI-12' 'Добавление оценки пересчитывает средний балл' {
    Select-InCombo 'SubjectInput' 'Физика'
    Select-InCombo 'GradeInput' '4'
    Invoke-Button 'AddGradeButton'
    Wait-Until { (Get-Number 'AverageText') -eq '4.00' } 20 'средний балл 4.00'
    Assert-That ((Get-ItemCount 'GradesGrid' $DataItem) -eq 1) 'В таблице должна быть одна оценка'
    "средний балл $(Get-Label 'AverageText')"
}

Test-Step 'UI-13' 'Изменение выбранной оценки' {
    Select-Element (Get-FirstItem 'GradesGrid' $DataItem)
    Wait-Until { Test-Enabled 'SaveGradeButton' } 10 'доступность сохранения'
    Select-InCombo 'GradeInput' '5'
    Invoke-Button 'SaveGradeButton'
    Wait-Until { (Get-Number 'AverageText') -eq '5.00' } 20 'средний балл 5.00'
    "средний балл $(Get-Label 'AverageText')"
}

Test-Step 'UI-14' 'Удаление оценки с подтверждением' {
    Select-Element (Get-FirstItem 'GradesGrid' $DataItem)
    Wait-Until { Test-Enabled 'DeleteGradeButton' } 10 'доступность удаления'
    Invoke-Button 'DeleteGradeButton'
    $question = Close-Dialog 'no'
    Start-Sleep -Milliseconds 700
    Assert-That ((Get-ItemCount 'GradesGrid' $DataItem) -eq 1) 'Оценка удалена без подтверждения'
    Invoke-Button 'DeleteGradeButton'
    Close-Dialog 'yes' | Out-Null
    Wait-Until { (Get-Label 'AverageText') -eq ([string][char]0x2013) } 20 'прочерк вместо среднего балла'
    "вопрос: $question; после подтверждения оценок нет"
}

Test-Step 'UI-15' 'Пересдача заменяет оценку в расчётах' {
    Select-InCombo 'GradeStudentInput' 'Мария Соколова'
    Wait-Until { (Get-ItemCount 'GradesGrid' $DataItem) -eq 3 } 20 'три оценки'
    Wait-Until { (Get-Number 'AverageText') -eq '4.00' } 15 'средний балл 4.00'
    Save-Screenshot 'app-grades'
    "оценок 3, средний балл $(Get-Label 'AverageText'); $(Get-Label 'GradesCountText')"
}

Test-Step 'UI-16' 'Быстрое переключение между студентами' {
    foreach ($name in @("№ $($ivan.recordNumber)", 'Мария Соколова', 'Олег Новиков', "№ $($ivan.recordNumber)", 'Анна Белова')) {
        $combo = Find-ById $script:Window 'GradeStudentInput'
        $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
        foreach ($item in @(Find-All $combo $ListItem)) {
            if ((Get-ElementText $item) -like "*$name*") { Select-Element $item; break }
        }
    }
    try { (Find-ById $script:Window 'GradeStudentInput').GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse() } catch { }
    Wait-Until { (Get-Number 'AverageText') -eq '3.50' } 20 'средний балл Анны Беловой 3.50'
    Start-Sleep -Seconds 2
    Assert-That ((Get-Number 'AverageText') -eq '3.50') 'После ожидания показан средний балл другого студента'
    Assert-That ((Get-ItemCount 'GradesGrid' $DataItem) -eq 2) 'Показаны оценки другого студента'
    'после пяти быстрых переключений показаны две оценки и средний балл 3.50 последнего выбранного студента'
}

Test-Step 'UI-17' 'Справочник групп: добавление, переименование, удаление' {
    Select-Tab 'GroupsTab'
    Wait-Until { (Get-ItemCount 'ItemsList') -eq 2 } 20 'две группы'
    Save-Screenshot 'app-groups'
    Set-Text 'NameInput' 'ИС-23'
    Invoke-Button 'AddButton'
    Wait-Until { (Get-ItemCount 'ItemsList') -eq 3 } 20 'три группы'
    Set-Text 'NameInput' 'ИС-33'
    Invoke-Button 'RenameButton'
    Wait-Until { (@(Get-Items 'ItemsList' | ForEach-Object { Get-DisplayText $_ }) -join ';') -like '*ИС-33*' } 20 'новое название'
    Invoke-Button 'DeleteButton'
    Close-Dialog 'yes' | Out-Null
    Wait-Until { (Get-ItemCount 'ItemsList') -eq 2 } 20 'две группы после удаления'
    'группа ИС-23 добавлена, переименована в ИС-33 и удалена после подтверждения'
}

Test-Step 'UI-18' 'Дубликат и удаление используемой группы отклоняются' {
    if (Test-Enabled 'NewButton') { Invoke-Button 'NewButton'; Start-Sleep -Milliseconds 500 }
    Set-Text 'NameInput' 'ис-21'
    Invoke-Button 'AddButton'
    $duplicate = Close-Dialog 'ok'
    Assert-That ($duplicate -like '*уже есть*') "Неожиданное сообщение: $duplicate"
    Select-InList 'ItemsList' 'ИС-21'
    Invoke-Button 'DeleteButton'
    Close-Dialog 'yes' | Out-Null
    $inUse = Close-Dialog 'ok'
    Assert-That ($inUse -like '*числятся студенты*') "Неожиданное сообщение: $inUse"
    Assert-That ((Get-ItemCount 'ItemsList') -eq 2) 'Количество групп изменилось'
    "дубликат: $duplicate; удаление: $inUse"
}

Test-Step 'UI-19' 'Справочник дисциплин' {
    Select-Tab 'SubjectsTab'
    Wait-Until { (Get-ItemCount 'ItemsList') -eq 3 } 20 'три дисциплины'
    Set-Text 'NameInput' 'Информатика'
    Invoke-Button 'AddButton'
    Wait-Until { (Get-ItemCount 'ItemsList') -eq 4 } 20 'четыре дисциплины'
    Save-Screenshot 'app-subjects'
    Select-InList 'ItemsList' 'Физика'
    Invoke-Button 'DeleteButton'
    Close-Dialog 'yes' | Out-Null
    $inUse = Close-Dialog 'ok'
    Assert-That ($inUse -like '*выставлены оценки*') "Неожиданное сообщение: $inUse"
    "добавлена дисциплина «Информатика»; удаление используемой дисциплины: $inUse"
}

Test-Step 'UI-20' 'Сводные данные по группе совпадают с API' {
    Select-Tab 'PerformanceTab'
    Wait-Until { (Get-Label 'SummaryGradesText') -ne '0' } 20 'сводные показатели'
    Select-InCombo 'PerformanceGroupFilter' 'ИС-21'
    $summary = Invoke-Api 'Get' "/api/performance/summary?groupId=$($is21.id)"
    $expected = ([double]$summary.average).ToString('F2', [System.Globalization.CultureInfo]::InvariantCulture)
    Wait-Until { (Get-Number 'SummaryAverageText') -eq $expected } 20 "средний балл группы $expected"
    Wait-Until { (Get-ItemCount 'GroupTable' $DataItem) -ge 5 } 20 'строки сводной таблицы'
    Assert-That ((Get-Label 'SummaryGradesText') -eq [string]$summary.gradesCount) 'Количество оценок не совпадает с API'
    Save-Screenshot 'app-performance'
    Select-InCombo 'PerformanceSubjectFilter' 'Математика'
    $bySubject = Invoke-Api 'Get' "/api/performance/summary?groupId=$($is21.id)&subjectId=$($math.id)"
    $expectedSubject = ([double]$bySubject.average).ToString('F2', [System.Globalization.CultureInfo]::InvariantCulture)
    Wait-Until { (Get-Number 'SummaryAverageText') -eq $expectedSubject } 20 "средний балл по дисциплине $expectedSubject"
    Select-InCombo 'PerformanceSubjectFilter' 'Все дисциплины'
    "группа ИС-21: средний балл $expected, по математике $expectedSubject, оценок $($summary.gradesCount)"
}

Test-Step 'UI-21' 'Список неудовлетворительных оценок' {
    Select-InCombo 'PerformanceGroupFilter' 'Все группы'
    Wait-Until { (Get-ItemCount 'UnsatisfactoryGrid' $DataItem) -eq 1 } 20 'одна запись о неудовлетворительной оценке'
    $api = @(Invoke-Api 'Get' '/api/performance/unsatisfactory')
    Assert-That ($api.Count -eq 1 -and $api[0].student.fullName -eq 'Анна Белова') 'API вернул другой список'
    'в списке одна запись: Анна Белова, физика; пересданная оценка Марии Соколовой не показана'
}

Test-Step 'UI-22' 'Отключение API не приводит к аварийному завершению' {
    Stop-Api
    Invoke-Button 'RefreshButton'
    Wait-Until { Test-Visible 'ConnectionText' } 40 'сообщение об отсутствии связи'
    Assert-That (-not $script:Client.HasExited) 'Клиент завершился'
    Save-Screenshot 'app-offline'
    "сообщение: $(Get-Label 'ConnectionText')"
}

Test-Step 'UI-23' 'После восстановления связи данные загружаются автоматически' {
    Start-Api
    Wait-Until { -not (Test-Visible 'ConnectionText') } 60 'исчезновение сообщения об отсутствии связи'
    Wait-Until { (Get-Label 'SummaryGradesText') -ne '0' } 20 'сводные показатели после восстановления'
    'сообщение скрыто без действий пользователя, раздел перезагружен'
}

Test-Step 'UI-24' 'Данные сохраняются после перезапуска системы' {
    Stop-Client
    Stop-Api
    Start-Api
    Start-Client
    Set-WindowSize $windowWidth $windowHeight
    Wait-Until { (Get-StudentCount) -eq 6 } 30 'шесть студентов после перезапуска'
    $labels = (@(Get-Items 'StudentsList' | ForEach-Object { Get-DisplayText $_ }) -join '; ')
    Assert-That ($labels -like '*Пётр Иванов-Смирнов*') 'Изменённый студент не найден после перезапуска'
    'после перезапуска API и клиента в списке шесть студентов, изменения сохранены'
}

Test-Step 'UI-25' 'Минимальный размер окна' {
    Select-InList 'StudentsList' "№ $($ivan.recordNumber)"
    Wait-Until { (Get-Number 'AverageText') -eq '4.00' } 15 'средний балл 4.00'
    Set-WindowSize 900 600
    Save-Screenshot 'app-min-size-students'
    foreach ($id in @('SearchInput', 'GroupFilter', 'StudentsList', 'StudentNameInput', 'StudentGroupInput', 'AddStudentButton', 'SaveStudentButton', 'RefreshButton')) {
        Assert-That (Test-Visible $id) "Элемент $id не виден при размере 900 x 600"
    }
    Select-Tab 'PerformanceTab'
    Wait-Until { (Get-Label 'SummaryGradesText') -ne '0' } 20 'сводные показатели'
    Select-InCombo 'PerformanceGroupFilter' 'ИС-21'
    Wait-Until { (Get-ItemCount 'GroupTable' $DataItem) -ge 1 } 20 'строки сводной таблицы'
    Save-Screenshot 'app-min-size-performance'
    Set-WindowSize $windowWidth $windowHeight
    'при размере 900 x 600 основные элементы раздела «Студенты» видны'
}

# ---------- Итог ----------

try { Stop-Client } catch { Write-Log "Клиент не закрыт: $($_.Exception.Message)" }
try { Stop-Api } catch { Write-Log "API не остановлен: $($_.Exception.Message)" }

$failed = @($script:Results | Where-Object { $_.Outcome -ne 'PASS' })
$report = New-Object System.Collections.ArrayList
[void]$report.Add('# Протокол функциональной проверки на Windows')
[void]$report.Add('')
[void]$report.Add("Дата: $(Get-Date -Format 'yyyy-MM-dd HH:mm') UTC$((Get-Date).ToString('zzz'))  ")
[void]$report.Add("Система: $([System.Environment]::OSVersion.VersionString)  ")
[void]$report.Add("dotnet: $(dotnet --version)  ")
[void]$report.Add("Итог: пройдено $($script:Results.Count - $failed.Count) из $($script:Results.Count)")
[void]$report.Add('')
[void]$report.Add('| № | Сценарий | Итог | Фактический результат |')
[void]$report.Add('|---|---|---|---|')
foreach ($result in $script:Results) {
    $details = ($result.Details -replace '\|', '/' -replace '\s+', ' ').Trim()
    [void]$report.Add("| $($result.Id) | $($result.Title) | $($result.Outcome) | $details |")
}
Set-Content -Path (Join-Path $OutDir 'ui-check-report.md') -Value $report -Encoding UTF8
Write-Log "Итог: пройдено $($script:Results.Count - $failed.Count) из $($script:Results.Count)"

if ($failed.Count -gt 0) { exit 1 }
exit 0
