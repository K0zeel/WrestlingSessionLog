using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using System.IO;
using System.Text;

namespace WrestlingSessionLog;

public sealed class DatabaseService
{
    public static readonly string[] TimeSlots = ["15:00", "16:30", "18:00"];
    public static readonly string[] Days =
    [
        "Понедельник", "Вторник", "Среда", "Четверг", "Пятница", "Суббота", "Воскресенье"
    ];

    private static readonly string[] SeedLastNames =
    [
        "Иванов", "Петров", "Сидоров", "Кузнецов", "Смирнов", "Попов", "Васильев", "Соколов",
        "Михайлов", "Новиков", "Федоров", "Морозов", "Волков", "Алексеев", "Лебедев"
    ];
    private static readonly string[] SeedFirstNames =
    [
        "Александр", "Дмитрий", "Максим", "Иван", "Артем", "Никита", "Егор", "Кирилл",
        "Михаил", "Матвей", "Роман", "Илья", "Даниил", "Тимур", "Владислав"
    ];
    private static readonly string[] SeedPatronymics =
    [
        "Александрович", "Дмитриевич", "Иванович", "Сергеевич", "Андреевич", "Михайлович",
        "Павлович", "Викторович", "Олегович", "Николаевич", "Артемович", "Романович"
    ];

    private readonly string _connectionString;
    public string DatabaseFilePath { get; }

    public DatabaseService(string dbPath)
    {
        DatabaseFilePath = Path.GetFullPath(dbPath);
        _connectionString = $"Data Source={dbPath}";
        Initialize();
    }

    public List<Coach> GetCoaches()
    {
        const string sql = "SELECT Id, Name FROM Coaches ORDER BY Name;";
        return QueryList(sql, static reader => new Coach
        {
            Id = reader.GetInt32(0),
            Name = reader.GetString(1)
        });
    }

    public Coach AddCoach(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Coach name is required.");
        }

        using var connection = CreateOpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Coaches(Name)
            VALUES ($name)
            ON CONFLICT(Name) DO UPDATE SET Name = excluded.Name
            RETURNING Id, Name;
            """;
        cmd.Parameters.AddWithValue("$name", name.Trim());
        using var reader = cmd.ExecuteReader();
        reader.Read();
        return new Coach
        {
            Id = reader.GetInt32(0),
            Name = reader.GetString(1)
        };
    }

    public List<Student> GetStudents()
    {
        const string sql = "SELECT Id, FullName, Age, WeightCategory FROM Students ORDER BY FullName;";
        return QueryList(sql, MapStudent);
    }

    public List<Student> GetStudentsByGroup(int groupId)
    {
        using var connection = CreateOpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT s.Id, s.FullName, s.Age, s.WeightCategory
            FROM Students s
            INNER JOIN GroupStudents gs ON gs.StudentId = s.Id
            WHERE gs.GroupId = $groupId
            ORDER BY s.FullName;
            """;
        cmd.Parameters.AddWithValue("$groupId", groupId);
        return ReadList(cmd, MapStudent);
    }

    public void AddStudent(string fullName, int age, string weightCategory)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new ArgumentException("Student full name is required.");
        }

        if (age <= 0)
        {
            throw new ArgumentException("Age should be positive.");
        }

        if (string.IsNullOrWhiteSpace(weightCategory))
        {
            throw new ArgumentException("Weight category is required.");
        }

        using var connection = CreateOpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Students(FullName, Age, WeightCategory)
            VALUES ($fullName, $age, $weightCategory);
            """;
        cmd.Parameters.AddWithValue("$fullName", fullName.Trim());
        cmd.Parameters.AddWithValue("$age", age);
        cmd.Parameters.AddWithValue("$weightCategory", weightCategory.Trim());
        cmd.ExecuteNonQuery();
    }

    public void AssignStudentToGroup(int studentId, int groupId)
    {
        using var connection = CreateOpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO GroupStudents(GroupId, StudentId)
            VALUES ($groupId, $studentId)
            ON CONFLICT(GroupId, StudentId) DO NOTHING;
            """;
        cmd.Parameters.AddWithValue("$groupId", groupId);
        cmd.Parameters.AddWithValue("$studentId", studentId);
        cmd.ExecuteNonQuery();
    }

    public int GetOrCreateGroup(string day, string time)
    {
        using var connection = CreateOpenConnection();

        using var getCmd = connection.CreateCommand();
        getCmd.CommandText = "SELECT Id FROM Groups WHERE DayOfWeek = $day AND TimeSlot = $time;";
        getCmd.Parameters.AddWithValue("$day", day);
        getCmd.Parameters.AddWithValue("$time", time);
        var idObj = getCmd.ExecuteScalar();
        if (idObj is long id)
        {
            return (int)id;
        }

        using var insertCmd = connection.CreateCommand();
        insertCmd.CommandText = """
            INSERT INTO Groups(DayOfWeek, TimeSlot)
            VALUES ($day, $time)
            RETURNING Id;
            """;
        insertCmd.Parameters.AddWithValue("$day", day);
        insertCmd.Parameters.AddWithValue("$time", time);
        return Convert.ToInt32(insertCmd.ExecuteScalar());
    }

    public List<AttendanceRow> GetAttendance(DateOnly date, int groupId)
    {
        var result = new List<AttendanceRow>();
        using var connection = CreateOpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT s.Id, s.FullName, COALESCE(a.Present, 0) AS Present
            FROM GroupStudents gs
            INNER JOIN Students s ON s.Id = gs.StudentId
            LEFT JOIN Attendances a
                ON a.StudentId = s.Id
                AND a.GroupId = $groupId
                AND a.SessionDate = $sessionDate
            WHERE gs.GroupId = $groupId
            ORDER BY s.FullName;
            """;
        cmd.Parameters.AddWithValue("$groupId", groupId);
        cmd.Parameters.AddWithValue("$sessionDate", date.ToString("yyyy-MM-dd"));
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new AttendanceRow
            {
                StudentId = reader.GetInt32(0),
                StudentName = reader.GetString(1),
                IsPresent = reader.GetBoolean(2)
            });
        }

        return result;
    }

    public void SaveAttendance(DateOnly date, int groupId, int coachId, IEnumerable<AttendanceRow> rows)
    {
        using var connection = CreateOpenConnection();
        using var tx = connection.BeginTransaction();
        foreach (var row in rows)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO Attendances(StudentId, GroupId, CoachId, SessionDate, Present)
                VALUES ($studentId, $groupId, $coachId, $sessionDate, $present)
                ON CONFLICT(StudentId, GroupId, SessionDate)
                DO UPDATE SET Present = excluded.Present, CoachId = excluded.CoachId;
                """;
            cmd.Parameters.AddWithValue("$studentId", row.StudentId);
            cmd.Parameters.AddWithValue("$groupId", groupId);
            cmd.Parameters.AddWithValue("$coachId", coachId);
            cmd.Parameters.AddWithValue("$sessionDate", date.ToString("yyyy-MM-dd"));
            cmd.Parameters.AddWithValue("$present", row.IsPresent ? 1 : 0);
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public void ExportAttendanceToText(string filePath, DateOnly date, int groupId)
    {
        var rows = GetAttendance(date, groupId);
        var lines = rows
            .Select(r => $"{r.StudentName} - {(r.IsPresent ? "присутствовал" : "отсутствовал")}")
            .ToList();
        File.WriteAllLines(filePath, lines, Encoding.UTF8);
    }

    public void ImportFromExcel(string filePath, int? targetGroupId = null)
    {
        using var workbook = new XLWorkbook(filePath);
        if (!workbook.TryGetWorksheet("Students", out var studentsSheet))
        {
            return;
        }

        foreach (var row in studentsSheet.RowsUsed().Skip(1))
        {
            var fullName = row.Cell(1).GetString().Trim();
            if (string.IsNullOrWhiteSpace(fullName))
            {
                continue;
            }

            var age = row.Cell(2).TryGetValue<int>(out var parsedAge) ? parsedAge : 0;
            var weight = row.Cell(3).GetString().Trim();
            if (age <= 0 || string.IsNullOrWhiteSpace(weight))
            {
                continue;
            }

            UpsertStudent(fullName, age, weight);
            if (!targetGroupId.HasValue)
            {
                continue;
            }

            var studentId = GetStudentIdByName(fullName);
            if (studentId != 0)
            {
                AssignStudentToGroup(studentId, targetGroupId.Value);
            }
        }
    }

    private void Initialize()
    {
        using var connection = CreateOpenConnection();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Coaches(
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL UNIQUE
            );

            CREATE TABLE IF NOT EXISTS Students(
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FullName TEXT NOT NULL UNIQUE,
                Age INTEGER NOT NULL,
                WeightCategory TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Groups(
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                DayOfWeek TEXT NOT NULL,
                TimeSlot TEXT NOT NULL,
                UNIQUE(DayOfWeek, TimeSlot)
            );

            CREATE TABLE IF NOT EXISTS GroupStudents(
                GroupId INTEGER NOT NULL,
                StudentId INTEGER NOT NULL,
                PRIMARY KEY(GroupId, StudentId),
                FOREIGN KEY(GroupId) REFERENCES Groups(Id),
                FOREIGN KEY(StudentId) REFERENCES Students(Id)
            );

            CREATE TABLE IF NOT EXISTS Attendances(
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                StudentId INTEGER NOT NULL,
                GroupId INTEGER NOT NULL,
                CoachId INTEGER NOT NULL,
                SessionDate TEXT NOT NULL,
                Present INTEGER NOT NULL,
                FOREIGN KEY(StudentId) REFERENCES Students(Id),
                FOREIGN KEY(GroupId) REFERENCES Groups(Id),
                FOREIGN KEY(CoachId) REFERENCES Coaches(Id),
                UNIQUE(StudentId, GroupId, SessionDate)
            );
            """;
        cmd.ExecuteNonQuery();

        foreach (var day in Days)
        {
            foreach (var time in TimeSlots)
            {
                GetOrCreateGroup(day, time);
            }
        }

        NormalizeSyntheticStudentNames();
        EnsureSeedStudentsPerGroup();
    }

    private void UpsertStudent(string fullName, int age, string weightCategory)
    {
        using var connection = CreateOpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Students(FullName, Age, WeightCategory)
            VALUES ($fullName, $age, $weightCategory)
            ON CONFLICT(FullName)
            DO UPDATE SET Age = excluded.Age, WeightCategory = excluded.WeightCategory;
            """;
        cmd.Parameters.AddWithValue("$fullName", fullName);
        cmd.Parameters.AddWithValue("$age", age);
        cmd.Parameters.AddWithValue("$weightCategory", weightCategory);
        cmd.ExecuteNonQuery();
    }

    private int GetStudentIdByName(string fullName)
    {
        using var connection = CreateOpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id FROM Students WHERE FullName = $fullName;";
        cmd.Parameters.AddWithValue("$fullName", fullName);
        var idObj = cmd.ExecuteScalar();
        return idObj is long id ? (int)id : 0;
    }

    private void EnsureSeedStudentsPerGroup()
    {
        var usedNames = new HashSet<string>(GetStudents().Select(s => s.FullName));
        var namePool = BuildSeedFullNames(500);
        var nameIndex = 0;

        foreach (var day in Days)
        {
            foreach (var time in TimeSlots)
            {
                var groupId = GetOrCreateGroup(day, time);
                var currentStudents = GetStudentsByGroup(groupId);
                if (currentStudents.Count >= 10)
                {
                    continue;
                }

                for (var i = currentStudents.Count + 1; i <= 10; i++)
                {
                    var studentName = GetNextUniqueSeedName(namePool, usedNames, ref nameIndex);
                    var age = 10 + (i % 8);
                    var weight = $"{26 + i * 2}-{28 + i * 2} кг";
                    UpsertStudent(studentName, age, weight);
                    var studentId = GetStudentIdByName(studentName);
                    if (studentId != 0)
                    {
                        AssignStudentToGroup(studentId, groupId);
                        usedNames.Add(studentName);
                    }
                }
            }
        }
    }

    private void NormalizeSyntheticStudentNames()
    {
        var syntheticIds = new List<int>();
        using (var connection = CreateOpenConnection())
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                SELECT Id
                FROM Students
                WHERE FullName LIKE 'Ученик %';
                """;
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                syntheticIds.Add(reader.GetInt32(0));
            }
        }

        if (syntheticIds.Count == 0)
        {
            return;
        }

        var usedNames = new HashSet<string>(GetStudents().Select(s => s.FullName));
        var namePool = BuildSeedFullNames(500);
        var nameIndex = 0;

        foreach (var studentId in syntheticIds)
        {
            var newName = GetNextUniqueSeedName(namePool, usedNames, ref nameIndex);
            UpdateStudentNameById(studentId, newName);
            usedNames.Add(newName);
        }
    }

    private void UpdateStudentNameById(int studentId, string newFullName)
    {
        using var connection = CreateOpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE Students
            SET FullName = $newFullName
            WHERE Id = $studentId;
            """;
        cmd.Parameters.AddWithValue("$newFullName", newFullName);
        cmd.Parameters.AddWithValue("$studentId", studentId);
        cmd.ExecuteNonQuery();
    }

    private static List<string> BuildSeedFullNames(int requiredCount)
    {
        var result = new List<string>(requiredCount);
        foreach (var lastName in SeedLastNames)
        {
            foreach (var firstName in SeedFirstNames)
            {
                foreach (var patronymic in SeedPatronymics)
                {
                    result.Add($"{lastName} {firstName} {patronymic}");
                    if (result.Count >= requiredCount)
                    {
                        return result;
                    }
                }
            }
        }

        return result;
    }

    private static string GetNextUniqueSeedName(
        List<string> namePool,
        HashSet<string> usedNames,
        ref int nameIndex)
    {
        while (nameIndex < namePool.Count)
        {
            var candidate = namePool[nameIndex++];
            if (!usedNames.Contains(candidate))
            {
                return candidate;
            }
        }

        var fallbackCounter = 1;
        while (true)
        {
            var fallback = $"Смирнов Алексей Иванович {fallbackCounter}";
            if (!usedNames.Contains(fallback))
            {
                return fallback;
            }

            fallbackCounter++;
        }
    }

    private SqliteConnection CreateOpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private List<T> QueryList<T>(string sql, Func<SqliteDataReader, T> mapper)
    {
        using var connection = CreateOpenConnection();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        return ReadList(cmd, mapper);
    }

    private static List<T> ReadList<T>(SqliteCommand cmd, Func<SqliteDataReader, T> mapper)
    {
        var result = new List<T>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(mapper(reader));
        }

        return result;
    }

    private static Student MapStudent(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        FullName = reader.GetString(1),
        Age = reader.GetInt32(2),
        WeightCategory = reader.GetString(3)
    };
}
