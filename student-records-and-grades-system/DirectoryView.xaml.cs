using System.Windows;
using System.Windows.Controls;
using StudentRecords.Contracts;

namespace student_records_and_grades_system;

public enum DirectoryKind
{
    Groups,
    Subjects,
}

/// <summary>Запись справочника в списке. <see cref="UsageCount"/> - число связанных студентов или оценок.</summary>
public sealed record DirectoryItem(Guid Id, string Name, int UsageCount, string Label);

/// <summary>Раздел справочника. Один и тот же элемент обслуживает учебные группы и дисциплины.</summary>
public partial class DirectoryView : UserControl, ISection
{
    private Session session = null!;
    private DirectoryKind kind;
    private bool updating;

    public DirectoryView()
    {
        InitializeComponent();
        ShowSelected();
    }

    private bool IsGroups => kind == DirectoryKind.Groups;

    private DirectoryItem? Selected => ItemsList.SelectedItem as DirectoryItem;

    public void Attach(Session session, DirectoryKind kind)
    {
        this.session = session;
        this.kind = kind;
        TitleText.Text = IsGroups ? "Учебные группы" : "Дисциплины";
        HintText.Text = IsGroups
            ? "Группа выбирается из этого списка при добавлении студента. Удалить можно только группу без студентов."
            : "Дисциплина выбирается из этого списка при выставлении оценки. Удалить можно только дисциплину без оценок.";
        NameLabel.Text = IsGroups ? "Название группы" : "Название дисциплины";
        NameInput.MaxLength = IsGroups ? FieldLimits.GroupName : FieldLimits.SubjectName;
        ShowSelected();
    }

    public Task ReloadAsync() => session.RunAsync(() => LoadAsync(Selected?.Id));

    private async Task LoadAsync(Guid? select)
    {
        ListStateText.Text = ItemsList.Items.Count == 0 ? "Загрузка…" : string.Empty;
        var items = IsGroups
            ? (await session.Api.GetGroupsAsync())
                .Select(group => new DirectoryItem(group.Id, group.Name, group.StudentsCount, $"{group.Name} · студентов: {group.StudentsCount}"))
                .ToList()
            : (await session.Api.GetSubjectsAsync())
                .Select(subject => new DirectoryItem(subject.Id, subject.Name, subject.GradesCount, $"{subject.Name} · оценок: {subject.GradesCount}"))
                .ToList();

        updating = true;
        try
        {
            ItemsList.ItemsSource = items;
            ItemsList.SelectedItem = items.FirstOrDefault(item => item.Id == select);
        }
        finally
        {
            updating = false;
        }

        ListStateText.Text = items.Count == 0 ? "Справочник пуст. Введите название справа и нажмите «Добавить»." : string.Empty;
        session.SetStatus($"Записей в справочнике: {items.Count}");
        ShowSelected();
        if (ItemsList.SelectedItem is not null)
            ItemsList.ScrollIntoView(ItemsList.SelectedItem);
    }

    private void ShowSelected()
    {
        var item = Selected;
        FormTitle.Text = item is null ? "Новая запись" : "Изменение записи";
        NameInput.Text = item?.Name ?? string.Empty;
        if (item is null)
            UsageText.Text = string.Empty;
        else if (IsGroups)
            UsageText.Text = item.UsageCount == 0 ? "В группе нет студентов." : $"Студентов в группе: {item.UsageCount}. Новое название сразу появится у всех студентов группы.";
        else
            UsageText.Text = item.UsageCount == 0 ? "По дисциплине нет оценок." : $"Оценок по дисциплине: {item.UsageCount}. Новое название сразу появится во всех оценках.";

        AddButton.IsEnabled = item is null;
        RenameButton.IsEnabled = item is not null;
        DeleteButton.IsEnabled = item is not null;
        NewButton.IsEnabled = item is not null;
    }

    private void ItemsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!updating)
            ShowSelected();
    }

    private async void Add_Click(object sender, RoutedEventArgs e)
    {
        var name = NameInput.Text;
        await session.RunAsync(async () =>
        {
            var id = IsGroups
                ? (await session.Api.CreateGroupAsync(name)).Id
                : (await session.Api.CreateSubjectAsync(name)).Id;
            await LoadAsync(id);
            session.SetStatus(IsGroups ? "Учебная группа добавлена" : "Дисциплина добавлена");
        }, blockUi: true);
    }

    private async void Rename_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not DirectoryItem item)
            return;

        var name = NameInput.Text;
        await session.RunAsync(async () =>
        {
            if (IsGroups)
                await session.Api.RenameGroupAsync(item.Id, name);
            else
                await session.Api.RenameSubjectAsync(item.Id, name);
            await LoadAsync(item.Id);
            session.SetStatus(IsGroups ? "Учебная группа переименована" : "Дисциплина переименована");
        }, blockUi: true);
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not DirectoryItem item)
            return;
        var question = IsGroups ? $"Удалить учебную группу «{item.Name}»?" : $"Удалить дисциплину «{item.Name}»?";
        if (!Session.Confirm(question))
            return;

        await session.RunAsync(async () =>
        {
            if (IsGroups)
                await session.Api.DeleteGroupAsync(item.Id);
            else
                await session.Api.DeleteSubjectAsync(item.Id);
            await LoadAsync(null);
            session.SetStatus(IsGroups ? "Учебная группа удалена" : "Дисциплина удалена");
        }, blockUi: true);
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        ItemsList.SelectedItem = null;
        NameInput.Focus();
    }
}
