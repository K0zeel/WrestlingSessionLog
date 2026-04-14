using ClosedXML.Excel;

namespace WrestlingSessionLog.Tests;

public sealed class DatabaseServiceTests
{
    [Fact]
    public void Initialize_CreatesGroupsWithoutAutomaticStudents()
    {
        using var fixture = new TestDbFixture();
        var db = fixture.Database;

        var groupId = db.GetOrCreateGroup("Понедельник", "15:00");
        var students = db.GetStudentsByGroup(groupId);

        Assert.Empty(students);
    }

    [Fact]
    public void AddCoach_AddsAndReturnsCoach()
    {
        using var fixture = new TestDbFixture();
        var db = fixture.Database;

        var coach = db.AddCoach("Иванов И.И.");
        var allCoaches = db.GetCoaches();

        Assert.True(coach.Id > 0);
        Assert.Contains(allCoaches, c => c.Id == coach.Id && c.Name == "Иванов И.И.");
    }

    [Fact]
    public void AddStudentAndAssignToGroup_StudentAppearsInSelectedGroup()
    {
        using var fixture = new TestDbFixture();
        var db = fixture.Database;
        var groupId = db.GetOrCreateGroup("Вторник", "16:30");
        var uniqueName = $"Смирнов Алексей Павлович {Guid.NewGuid():N}";

        db.AddStudent(uniqueName, 14, "46-48 кг");
        var studentId = db.GetStudents().Single(s => s.FullName == uniqueName).Id;
        db.AssignStudentToGroup(studentId, groupId);

        var groupStudents = db.GetStudentsByGroup(groupId);
        Assert.Contains(groupStudents, s => s.Id == studentId);
    }

    [Fact]
    public void SaveAttendance_PersistsAndReturnsMarkedPresence()
    {
        using var fixture = new TestDbFixture();
        var db = fixture.Database;
        var groupId = db.GetOrCreateGroup("Среда", "18:00");
        var coach = db.AddCoach("Петров П.П.");
        var date = new DateOnly(2026, 04, 10);
        var uniqueName = $"Тестов Алексей Сергеевич {Guid.NewGuid():N}";
        db.AddStudent(uniqueName, 13, "40-42 кг");
        var targetStudent = db.GetStudents().Single(s => s.FullName == uniqueName);
        db.AssignStudentToGroup(targetStudent.Id, groupId);

        db.SaveAttendance(date, groupId, coach.Id, new[]
        {
            new AttendanceRow
            {
                StudentId = targetStudent.Id,
                StudentName = targetStudent.FullName,
                IsPresent = true
            }
        });

        var rows = db.GetAttendance(date, groupId);
        var saved = rows.Single(r => r.StudentId == targetStudent.Id);
        Assert.True(saved.IsPresent);
    }

    [Fact]
    public void ImportAndExport_WorksForStudentsAndAttendanceTextFormat()
    {
        using var fixture = new TestDbFixture();
        var db = fixture.Database;
        var groupId = db.GetOrCreateGroup("Четверг", "15:00");
        var coach = db.AddCoach("Сидоров С.С.");
        var date = new DateOnly(2026, 04, 10);

        var importPath = Path.Combine(fixture.WorkDir, "students-import.xlsx");
        CreateStudentsImportFile(importPath);
        db.ImportFromExcel(importPath, groupId);

        var importedStudent = db.GetStudentsByGroup(groupId)
            .Single(s => s.FullName == "Орлов Артем Игоревич");

        db.SaveAttendance(date, groupId, coach.Id, new[]
        {
            new AttendanceRow
            {
                StudentId = importedStudent.Id,
                StudentName = importedStudent.FullName,
                IsPresent = false
            }
        });

        var exportPath = Path.Combine(fixture.WorkDir, "attendance.txt");
        db.ExportAttendanceToText(exportPath, date, groupId);
        var lines = File.ReadAllLines(exportPath);

        Assert.Contains(lines, l => l == "Орлов Артем Игоревич - отсутствовал");
    }

    private static void CreateStudentsImportFile(string filePath)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Students");
        sheet.Cell(1, 1).Value = "FullName";
        sheet.Cell(1, 2).Value = "Age";
        sheet.Cell(1, 3).Value = "WeightCategory";
        sheet.Cell(2, 1).Value = "Орлов Артем Игоревич";
        sheet.Cell(2, 2).Value = 13;
        sheet.Cell(2, 3).Value = "42-44 кг";
        workbook.SaveAs(filePath);
    }

    private sealed class TestDbFixture : IDisposable
    {
        public string WorkDir { get; }
        public DatabaseService Database { get; }

        public TestDbFixture()
        {
            WorkDir = Path.Combine(Path.GetTempPath(), $"wrestling-tests-{Guid.NewGuid():N}");
            Directory.CreateDirectory(WorkDir);
            var dbPath = Path.Combine(WorkDir, "test.db");
            Database = new DatabaseService(dbPath);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(WorkDir, recursive: true);
            }
            catch
            {
                // Ignore cleanup issues in temp test folder.
            }
        }
    }
}
