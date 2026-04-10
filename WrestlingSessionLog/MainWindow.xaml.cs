using System.Windows;
using Microsoft.Win32;
using System.IO;

namespace WrestlingSessionLog;

public partial class MainWindow : Window
{
    private const string DateTimeValidationMessage = "Выберите дату, день недели и время.";

    private readonly DatabaseService _database;
    private readonly Coach _coach;

    public MainWindow(DatabaseService database, Coach coach)
    {
        InitializeComponent();
        _database = database;
        _coach = coach;

        InitializeScreen();
    }

    private void InitializeScreen()
    {
        CoachTextBlock.Text = $"Текущий тренер: {_coach.Name}";
        DbPathTextBlock.Text = $"База данных (SQLite): {_database.DatabaseFilePath}";
        StudentNameTextBox.Text = "ФИО";
        StudentAgeTextBox.Text = "Возраст";
        WeightCategoryTextBox.Text = "Весовая категория";

        DayComboBox.ItemsSource = DatabaseService.Days;
        TimeComboBox.ItemsSource = DatabaseService.TimeSlots;
        DayComboBox.SelectedItem = MapDayOfWeek(DateTime.Today.DayOfWeek);
        TimeComboBox.SelectedItem = DatabaseService.TimeSlots[0];
        SessionDatePicker.SelectedDate = DateTime.Today;

        DayComboBox.SelectionChanged += FiltersChanged;
        TimeComboBox.SelectionChanged += FiltersChanged;
        SessionDatePicker.SelectedDateChanged += FiltersChanged;

        RefreshCurrentGroupData();
    }

    private static string MapDayOfWeek(DayOfWeek dayOfWeek) => dayOfWeek switch
    {
        DayOfWeek.Monday => "Понедельник",
        DayOfWeek.Tuesday => "Вторник",
        DayOfWeek.Wednesday => "Среда",
        DayOfWeek.Thursday => "Четверг",
        DayOfWeek.Friday => "Пятница",
        DayOfWeek.Saturday => "Суббота",
        _ => "Воскресенье"
    };

    private void RefreshCurrentGroupData()
    {
        var groupId = GetSelectedGroupId();
        if (groupId == 0)
        {
            StudentsDataGrid.ItemsSource = new List<Student>();
            AttendanceDataGrid.ItemsSource = null;
            return;
        }

        StudentsDataGrid.ItemsSource = _database.GetStudentsByGroup(groupId);
        LoadAttendance();
    }

    private void AddStudentButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!int.TryParse(StudentAgeTextBox.Text.Trim(), out var age))
            {
                MessageBox.Show("Возраст должен быть числом.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var studentFullName = StudentNameTextBox.Text.Trim();
            _database.AddStudent(studentFullName, age, WeightCategoryTextBox.Text);

            var studentId = _database.GetStudents()
                .FirstOrDefault(s => string.Equals(s.FullName, studentFullName, StringComparison.OrdinalIgnoreCase))
                ?.Id ?? 0;
            var groupId = GetSelectedGroupId();
            if (studentId != 0 && groupId != 0)
            {
                _database.AssignStudentToGroup(studentId, groupId);
            }

            RefreshCurrentGroupData();
            StudentNameTextBox.Clear();
            StudentAgeTextBox.Clear();
            WeightCategoryTextBox.Clear();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LoadAttendanceButton_Click(object sender, RoutedEventArgs e)
    {
        LoadAttendance();
    }

    private void SaveAttendanceButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!TryGetSelectedSession(out var day, out var time, out var date))
            {
                MessageBox.Show(DateTimeValidationMessage, "Внимание", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var groupId = _database.GetOrCreateGroup(day!, time!);
            var rows = AttendanceDataGrid.ItemsSource as IEnumerable<AttendanceRow> ?? [];
            _database.SaveAttendance(date, groupId, _coach.Id, rows);
            var autoExportPath = BuildAttendanceFilePath(day!, time!, date);
            _database.ExportAttendanceToText(autoExportPath, date, groupId);
            MessageBox.Show($"Посещаемость сохранена.\nФайл: {autoExportPath}", "Готово", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ImportButton_Click(object sender, RoutedEventArgs e)
    {
        var openFileDialog = new OpenFileDialog
        {
            Filter = "Excel files (*.xlsx)|*.xlsx",
            Title = "Импорт журнала из Excel"
        };
        if (openFileDialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var groupId = GetSelectedGroupId();
            _database.ImportFromExcel(openFileDialog.FileName, groupId == 0 ? null : groupId);
            RefreshCurrentGroupData();
            MessageBox.Show("Импорт учеников завершен.", "Готово", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка импорта", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        if (!TryGetSelectedSession(out var day, out var time, out var date))
        {
            MessageBox.Show(DateTimeValidationMessage, "Внимание", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var saveFileDialog = new SaveFileDialog
        {
            Filter = "Text files (*.txt)|*.txt",
            FileName = BuildAttendanceFileName(day!, time!, date),
            Title = "Экспорт посещаемости в файл"
        };
        if (saveFileDialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var groupId = _database.GetOrCreateGroup(day!, time!);
            _database.ExportAttendanceToText(saveFileDialog.FileName, date, groupId);
            MessageBox.Show("Экспорт завершен.", "Готово", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LoadAttendance()
    {
        if (!TryGetSelectedSession(out var day, out var time, out var date))
        {
            AttendanceDataGrid.ItemsSource = null;
            return;
        }

        var groupId = _database.GetOrCreateGroup(day!, time!);
        AttendanceDataGrid.ItemsSource = _database.GetAttendance(date, groupId);
    }

    private int GetSelectedGroupId()
    {
        if (DayComboBox.SelectedItem is not string day || TimeComboBox.SelectedItem is not string time)
        {
            return 0;
        }

        return _database.GetOrCreateGroup(day, time);
    }

    private bool TryGetSelectedSession(out string? day, out string? time, out DateOnly date)
    {
        day = DayComboBox.SelectedItem as string;
        time = TimeComboBox.SelectedItem as string;
        if (SessionDatePicker.SelectedDate is not DateTime selectedDate || day is null || time is null)
        {
            date = default;
            return false;
        }

        date = DateOnly.FromDateTime(selectedDate);
        return true;
    }

    private void FiltersChanged(object? sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        RefreshCurrentGroupData();
    }

    private string BuildAttendanceFilePath(string day, string time, DateOnly date)
    {
        var exportsDir = Path.Combine(AppContext.BaseDirectory, "attendance-exports");
        Directory.CreateDirectory(exportsDir);
        var fileName = BuildAttendanceFileName(day, time, date);
        return Path.Combine(exportsDir, fileName);
    }

    private static string BuildAttendanceFileName(string day, string time, DateOnly date)
    {
        return $"attendance-{date:yyyy-MM-dd}-{day}-{time.Replace(':', '-')}.txt";
    }
}