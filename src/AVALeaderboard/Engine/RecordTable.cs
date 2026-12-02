namespace AVALeaderboard.Engine;

public record RecordEntry(string Initials, int ToPar, int Course, int Holes);

/// <summary>
/// The ten best rounds, lowest against par first, kept in the user's application-data folder. A fresh table starts with
/// a few made-up rounds to beat, the way arcade machines shipped.
/// </summary>
public class RecordTable
{
    public const int Size = 10;
    public const int InitialsLength = 3;

    private static readonly string DefaultFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AVALeaderboard");

    private readonly string _folder;
    private string TablePath => Path.Combine(_folder, "records.txt");
    private readonly List<RecordEntry> _entries = [];

    public RecordTable(string? folder = null) => _folder = folder ?? DefaultFolder;

    public IReadOnlyList<RecordEntry> Entries => _entries;
    public int Best => _entries.Count > 0 ? _entries[0].ToPar : 0;
    public string LastInitials { get; private set; } = "AAA";

    private static readonly (string Initials, int ToPar, int Course, int Holes)[] Defaults =
    [
        ("ACE", -4, 0, 18), ("PRO", -2, 3, 18), ("TEE", -1, 1, 9), ("PAR", 0, 0, 18), ("GRN", 1, 2, 9),
        ("CUP", 3, 2, 18), ("PIN", 5, 1, 18), ("FWY", 7, 3, 18), ("BOG", 10, 0, 18), ("AVA", 14, 2, 18),
    ];

    public static RecordTable Load(string? folder = null)
    {
        var table = new RecordTable(folder);
        try
        {
            if (File.Exists(table.TablePath))
            {
                foreach (var line in File.ReadAllLines(table.TablePath))
                {
                    if (line.StartsWith("#last ")) { table.LastInitials = Clean(line[6..]); continue; }
                    var parts = line.Split('|');
                    if (parts.Length == 4 && int.TryParse(parts[1], out int toPar) && int.TryParse(parts[2], out int course) && int.TryParse(parts[3], out int holes))
                        table._entries.Add(new RecordEntry(Clean(parts[0]), toPar, course, holes));
                }
            }
            else table._entries.AddRange(Defaults.Select(d => new RecordEntry(d.Initials, d.ToPar, d.Course, d.Holes)));
        }
        catch
        {
            table._entries.Clear();
            table._entries.AddRange(Defaults.Select(d => new RecordEntry(d.Initials, d.ToPar, d.Course, d.Holes)));
        }
        table._entries.Sort((a, b) => a.ToPar.CompareTo(b.ToPar));
        return table;
    }

    public bool Qualifies(int toPar) => _entries.Count < Size || toPar < _entries[^1].ToPar;

    /// <summary>Adds a round and returns its place (0 = top), or −1 if it didn't make the table.</summary>
    public int Insert(string initials, int toPar, int course, int holes)
    {
        if (!Qualifies(toPar)) return -1;
        int index = _entries.FindIndex(e => toPar <= e.ToPar);
        if (index < 0) index = _entries.Count;
        _entries.Insert(index, new RecordEntry(Clean(initials), toPar, course, holes));
        if (_entries.Count > Size) _entries.RemoveRange(Size, _entries.Count - Size);
        LastInitials = Clean(initials);
        return index;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(_folder);
            var lines = new List<string> { $"#last {LastInitials}" };
            lines.AddRange(_entries.Select(e => $"{e.Initials}|{e.ToPar}|{e.Course}|{e.Holes}"));
            string temp = TablePath + ".tmp";
            File.WriteAllLines(temp, lines);
            File.Move(temp, TablePath, overwrite: true);
        }
        catch
        {
            // A read-only home folder just means the table isn't remembered.
        }
    }

    private static string Clean(string initials)
    {
        var chars = initials.ToUpperInvariant().Where(c => InitialsEntry.Alphabet.Contains(c)).Take(InitialsLength).ToArray();
        return new string(chars).PadRight(InitialsLength, ' ');
    }
}
