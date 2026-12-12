namespace StudentRecords.Core;

/// <summary>
/// Правила учёта оценок.
/// У студента может быть несколько оценок по одной дисциплине, все они хранятся как история.
/// Оценка с признаком пересдачи заменяет в расчётах последнюю учитываемую оценку
/// того же студента по той же дисциплине, выставленную раньше. Заменённая оценка остаётся
/// в истории, но не входит в средние баллы, распределение и список неудовлетворительных.
/// </summary>
public static class GradeRules
{
    /// <summary>Идентификаторы оценок, заменённых пересдачами.</summary>
    public static IReadOnlySet<long> FindSuperseded(IEnumerable<Grade> grades)
    {
        ArgumentNullException.ThrowIfNull(grades);
        var superseded = new HashSet<long>();
        foreach (var series in grades.GroupBy(grade => (grade.StudentId, grade.SubjectId)))
        {
            var counted = new Stack<long>();
            foreach (var grade in series.OrderBy(grade => grade.CreatedAt).ThenBy(grade => grade.Id))
            {
                if (grade.IsRetake && counted.Count > 0)
                    superseded.Add(counted.Pop());
                counted.Push(grade.Id);
            }
        }
        return superseded;
    }

    /// <summary>Оценки, которые участвуют в расчётах.</summary>
    public static IReadOnlyList<Grade> Counted(IEnumerable<Grade> grades)
    {
        var all = grades.ToList();
        var superseded = FindSuperseded(all);
        return all.Where(grade => !superseded.Contains(grade.Id)).ToList();
    }

    /// <summary>Средний балл по уже отобранным оценкам. Если оценок нет, результата нет (<c>null</c>).</summary>
    public static double? Average(IEnumerable<Grade> counted)
    {
        var values = counted.Select(grade => grade.Value).ToList();
        return values.Count == 0 ? null : values.Average();
    }

    /// <summary>Истина, если оценка выставлена раньше другой.</summary>
    public static bool IsEarlier(Grade grade, Grade other) =>
        grade.CreatedAt < other.CreatedAt || (grade.CreatedAt == other.CreatedAt && grade.Id < other.Id);
}
