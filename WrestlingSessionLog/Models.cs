namespace WrestlingSessionLog;

public sealed class Coach
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public sealed class Student
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public int Age { get; set; }
    public string WeightCategory { get; set; } = string.Empty;
}

public sealed class TrainingGroup
{
    public int Id { get; set; }
    public string DayOfWeek { get; set; } = string.Empty;
    public string TimeSlot { get; set; } = string.Empty;
}

public sealed class AttendanceRow
{
    public int StudentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public bool IsPresent { get; set; }
}
