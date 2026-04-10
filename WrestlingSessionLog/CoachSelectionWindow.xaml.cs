using System.Windows;

namespace WrestlingSessionLog;

public partial class CoachSelectionWindow : Window
{
    private readonly DatabaseService _database;

    public Coach? SelectedCoach { get; private set; }

    public CoachSelectionWindow(DatabaseService database)
    {
        InitializeComponent();
        _database = database;
        LoadCoaches();
    }

    private void LoadCoaches()
    {
        var coaches = _database.GetCoaches();
        CoachesComboBox.ItemsSource = coaches;
        if (coaches.Count > 0)
        {
            CoachesComboBox.SelectedIndex = 0;
        }
    }

    private void AddCoachButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var coach = _database.AddCoach(NewCoachTextBox.Text);
            var coaches = _database.GetCoaches();
            CoachesComboBox.ItemsSource = coaches;
            CoachesComboBox.SelectedItem = coaches.FirstOrDefault(x => x.Id == coach.Id);
            NewCoachTextBox.Clear();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void LoginButton_Click(object sender, RoutedEventArgs e)
    {
        if (CoachesComboBox.SelectedItem is not Coach coach)
        {
            MessageBox.Show("Сначала выберите или добавьте тренера.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SelectedCoach = coach;
        DialogResult = true;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
