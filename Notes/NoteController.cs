using SylverInk.FileIO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace SylverInk.Notes;

internal sealed partial class NoteController : IDisposable
{
    private short _canCompress; // -1 = Cannot compress, 1 = Can compress, 0 = Not tested.
    private bool _changed;
    private Serializer? _serializer;
    private byte? Structure;

    internal bool Changed
    {
        get => _changed;
        set
        {
            _changed = value;
            DatabaseChanged = DatabaseChanged || value;
        }
    }
    internal Database? DB { get; set; }
    internal bool EnforceNoForwardCompatibility { get; private set; }
    internal int Format { get; set; } = HighestSIDBFormat;
    private bool IndicesDirty { get; set; } = true;
    internal List<NoteRecord> IndexedRecords { get; private set; } = [];
    internal bool Loaded { get; set; }
    internal string? Name { get; set; }
    internal int RecordCount => Records.Count;
    private readonly Dictionary<SortType, Comparison<NoteRecord>> Sortings = new([
        new(SortType.ByChange, new Comparison<NoteRecord>((_rev1, _rev2) => _rev2.GetLastChangeObject().CompareTo(_rev1.GetLastChangeObject()))),
        new(SortType.ByCreation, new Comparison<NoteRecord>((_rev1, _rev2) => _rev2.GetCreatedObject().CompareTo(_rev1.GetCreatedObject()))),
        new(SortType.ByIndex, new Comparison<NoteRecord>((_rev1, _rev2) => _rev1.Index.CompareTo(_rev2.Index)))
        ]);
    internal Dictionary<Guid, NoteRecord> Records { get; } = [];
    internal Guid UUID { get; set; } = MakeUUID(UUIDType.Database);
    internal Dictionary<string, double> WordPercentages { get; } = [];

    internal NoteController(Database? DB = null)
    {
        this.DB = DB;
        InitializeRecords();
        Loaded = true;
    }

    internal NoteController(string dbFile, Database? DB = null)
    {
        this.DB = DB;

        ReloadSerializer();

        if (!File.Exists(dbFile) || !_serializer?.OpenRead(dbFile) is true)
        {
            string backup = FindBackup(dbFile);
            if (!string.IsNullOrWhiteSpace(backup))
            {
                ReloadSerializer();
                if (!_serializer?.OpenRead(backup) is true)
                {
                    MessageBox.Show(string.Format(CultureInfo.CurrentCulture, CacheUnableToLoadDatabase, dbFile), Strings.Title_Warning, MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }
        }

        InitializeRecords();
        ReloadSerializer();
        Loaded = true;
    }

    private Guid AddRecord(NoteRecord record)
    {
        Records.Add(record.UUID, record);
        IndicesDirty = true;
        RefreshRecentNotes();
        return record.UUID;
    }

    internal void Autosave(string filename, CancellationTokenSource? cts = null)
    {
        PropagateIndices();
        ReloadSerializer();

        if (!Open(filename, true, true))
            return;

        if (_serializer?.DatabaseFormat >= 7)
            _serializer?.WriteShortString(UUID.ToString());

        if (!_serializer?.Headless is true)
            _serializer?.WriteShortString(Name);

        if (_serializer?.DatabaseFormat >= 9)
            _serializer?.WriteByte(Structure ??= 0);

        var RecordCount = 0;
        foreach (NoteRecord record in Records.Values)
        {
            if (record.GetRevision().IsAutosave)
                RecordCount++;
        }

        _serializer?.WriteInt32(RecordCount);
        foreach (NoteRecord record in Records.Values)
        {
            if (cts?.IsCancellationRequested is true)
            {
                _serializer?.Close(cancel: true);
                return;
            }

            if (record.GetRevision().IsAutosave)
                record.EndAutosave(_serializer);
        }

        _serializer?.Close();
    }

    internal Guid CreateRecord(string entry, Guid? uuid = null)
    {
        Changed = true;
        IndicesDirty = true;

        NoteRecord Record = new(
            Index: Records.Count,
            Initial: TextConverter.Convert(entry, TextFormat.Plaintext, TextFormat.Xaml),
            DB: DB,
            UUID: uuid);

        return AddRecord(Record);
    }

    internal void CreateRevision(Guid uuid, string NewVersion) => CreateRevision(GetRecord(uuid), NewVersion);

    internal static void CreateRevision(NoteRecord? record, string NewVersion) => record?.CreateRevision(NewVersion);

    internal void DeleteRecord(Guid uuid)
    {
        NoteRecord? record = GetRecord(uuid);
        if (record is null)
            return;

        DB?.RemovePreviousNote(record);
        RemoveRecordTab(record);
        Records.Remove(uuid);

        for (int i = OpenQueries.Count - 1; i > -1; i--)
            OpenQueries[i].RequestClose(record);

        record.Delete();

        Changed = true;
        IndicesDirty = true;

        PropagateIndices();
        RefreshRecentNotes();
    }

    internal void DeserializeRecords()
    {
        if (_serializer is null || !_serializer.IsOpen)
            return;

        Format = _serializer?.DatabaseFormat ?? HighestSIDBFormat;

        if (Format > HighestSIDBFormat)
        {
            EnforceNoForwardCompatibility = true;
            _serializer?.Close();
            MessageBox.Show(Strings.Message_DatabaseTooNew, Strings.Title_Error, MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (Format >= 7)
        {
            string uuidString = _serializer?.ReadShortString() ?? string.Empty;
            if (!Guid.TryParse(uuidString, out var uuid))
                uuid = MakeUUID(UUIDType.Database);
            UUID = uuid;
        }

        if (!_serializer?.Headless is true)
            Name = _serializer?.ReadShortString();

        if (Format >= 9)
            Structure = _serializer?.ReadByte();

        int recordCount = _serializer?.ReadInt32() ?? 0;
        for (int i = 0; i < recordCount; i++)
        {
            NoteRecord record = new(DB);
            AddRecord(record.Deserialize(_serializer));
        }

        _serializer?.Close();
        Changed = false;
        IndicesDirty = true;
        PropagateIndices();
    }

    public void Dispose()
    {
        _serializer?.Dispose();
        IndexedRecords.Clear();
        Records.Clear();
        WordPercentages.Clear();
        DB = null;
        GC.SuppressFinalize(this);
    }

    public override bool Equals(object? obj)
    {
        if (obj is Database otherDB)
        {
            if (!otherDB.Name?.Equals(Name, StringComparison.OrdinalIgnoreCase) is true)
                return false;

            if (!otherDB.UUID.Equals(UUID))
                return false;

            return true;
        }

        if (obj is NoteController otherController)
        {
            if (!otherController.Name?.Equals(Name, StringComparison.OrdinalIgnoreCase) is true)
                return false;

            if (!otherController.UUID.Equals(UUID))
                return false;

            return true;
        }

        return false;
    }

    internal void EraseDatabase()
    {
        foreach (NoteRecord record in Records.Values)
            DeleteRecord(record.UUID);

        IndicesDirty = true;
        RefreshRecentNotes();
    }

    private static string FindBackup(string dbFile)
    {
        var Extensionless = Path.GetFileNameWithoutExtension(dbFile);
        for (int i = 1; i < 4; i++)
        {
            string backup = Path.Join(Path.GetDirectoryName(dbFile), $"{Extensionless}_{i}.sibk");
            if (File.Exists(backup))
                return backup;
        }

        return string.Empty;
    }

    public override int GetHashCode()
    {
        int parse = 0;
        var arr = UUID.ToByteArray();
        for (int i = 0; i < 4; i++)
        {
            var span = arr.AsSpan(i, 4).ToArray();
            parse ^= IntFromBytes(span);
        }
        return parse;
    }

    internal NoteRecord? GetRecord(int index)
    {
        PropagateIndices();

        try
        {
            if (index < 0 || index >= IndexedRecords.Count)
                return null;

            return IndexedRecords[index];
        }
        catch (Exception e)
        {
            App.LogException(e);
            return null;
        }
    }

    internal NoteRecord? GetRecord(Guid uuid) => HasRecord(uuid) ? Records[uuid] : null;

    internal bool HasRecord(Guid uuid) => Records.ContainsKey(uuid) && Records[uuid] != null;

    internal void InitializeRecords(bool newDatabase = true)
    {
        DelayVisualUpdates = true;
        while (OpenQueries.Count > 0)
            OpenQueries[^1].RequestClose();

        if (newDatabase)
            Records.Clear();

        DeserializeRecords();
        DelayVisualUpdates = false;
    }

    internal void MakeBackup()
    {
        ReloadSerializer();

        string file = DialogFileSelect(outgoing: true, filterIndex: 1, defaultName: Name);

        if (!_serializer?.OpenWrite(file) is true)
        {
            ShowTooltip(string.Format(CultureInfo.CurrentCulture, CacheFailedBackup.Format, file));
            return;
        }

        SerializeRecords();
        ReloadSerializer();

        ShowTooltip(string.Format(CultureInfo.CurrentCulture, CacheBackupSuccess.Format, file));
    }

    internal bool Open(string path, bool writing = false, bool hidden = false)
    {
        _serializer = new()
        {
            DatabaseFormat = (byte)Format,
            Flags = 1, // UseLZW
            Hidden = hidden,
        };

        if (writing)
            return _serializer.OpenWrite(path);

        return _serializer.OpenRead(path);
    }

    internal void PropagateIndices()
    {
        if (!IndicesDirty)
            return;

        IndexedRecords.Clear();

        foreach (NoteRecord record in Records.Values)
            IndexedRecords.Add(record);

        IndexedRecords.Sort((r1, r2) => r1.GetCreatedObject().CompareTo(r2.GetCreatedObject()));

        for (int i = 0; i < IndexedRecords.Count; i++)
            IndexedRecords[i].Index = i;

        IndicesDirty = false;
    }

    internal void ReloadSerializer()
    {
        _serializer?.Close();
        _serializer = new()
        {
            DatabaseFormat = (byte)Format,
            Flags = 1 // UseLZW
        };

        if (_canCompress == -1 || (_canCompress == 0 && !TestCanCompress()))
        {
            if (_serializer.DatabaseFormat > 14)
                _serializer.Flags = 0; // !UseLZW
            else
                _serializer.DatabaseFormat--;
        }
    }

    internal void RestoreAutosave(string filename)
    {
        if (_serializer is null)
            ReloadSerializer();

        if (!Open(filename))
            return;

        Format = _serializer?.DatabaseFormat ?? HighestSIDBFormat;

        if (Format > HighestSIDBFormat)
        {
            EnforceNoForwardCompatibility = true;
            _serializer?.Close();
            MessageBox.Show(Strings.Message_DatabaseTooNew, Strings.Title_Error, MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (Format >= 7)
        {
            string uuidString = _serializer?.ReadShortString() ?? string.Empty;
            if (!Guid.TryParse(uuidString, out var uuid))
                uuid = MakeUUID(UUIDType.Database);
            UUID = uuid;
        }

        if (!_serializer?.Headless is true)
            Name = _serializer?.ReadShortString();

        if (Format >= 9)
            Structure = _serializer?.ReadByte();

        int recordCount = _serializer?.ReadInt32() ?? 0;
        for (int i = 0; i < recordCount; i++)
        {
            string uuidString = _serializer?.ReadShortString() ?? string.Empty;

            if (!Guid.TryParse(uuidString, out var uuid))
                uuid = MakeUUID(UUIDType.Record);

            ref var record = ref CollectionsMarshal.GetValueRefOrAddDefault(Records, uuid, out bool exists);
            if (!exists)
            {
                record = new NoteRecord(DB)
                {
                    UUID = uuid,
                };
            }

            record?.RestoreFromAutosave(_serializer);
        }

        _serializer?.Close();
        Changed = true;
        IndicesDirty = true;
        PropagateIndices();
    }

    internal void Revert(DateTime targetDate)
    {
        var recordSnapshot = Records.Values.Cast<NoteRecord>().ToList();

        foreach (NoteRecord record in recordSnapshot)
        {
            while (OpenQueries.Count > 0)
                Concurrent(OpenQueries[^1].RequestClose, record);

            RemoveRecordTab(record);

            var RecordDate = record.GetCreatedObject().ToLocalTime();
            if (RecordDate.CompareTo(targetDate) > 0)
            {
                DeleteRecord(record.UUID);
                continue;
            }

            while (record.GetNumRevisions() > 0)
            {
                var newest = record.GetRevision();
                var newestDate = DateTime.FromBinary(newest.Created).ToLocalTime();
                if (newestDate.CompareTo(targetDate) <= 0)
                    break;

                record.DeleteRevision();
                Changed = true;
            }
        }

        Changed = true;
        IndicesDirty = true;
        PropagateIndices();
        RefreshRecentNotes();
    }

    /// <summary>
    /// Opens a serializer instance to a file or memory stream, writes the entire contents of the database to the serializer, and then closes the serializer.
    /// </summary>
    /// <returns>If and only if <paramref name="inMemory"/> is <seealso cref="true"/>, a byte array containing the serialized database. Otherwise, <seealso cref="null"/>.</returns>
    internal byte[]? SerializeRecords(bool inMemory = false)
    {
        PropagateIndices();

        if (inMemory)
        {
            ReloadSerializer();
            _serializer?.OpenWrite();
        }

        if (_serializer?.DatabaseFormat >= 7)
            _serializer?.WriteShortString(UUID.ToString());

        if (!_serializer?.Headless is true)
            _serializer?.WriteShortString(Name);

        if (_serializer?.DatabaseFormat >= 9)
            _serializer?.WriteByte(Structure ??= 0);

        _serializer?.WriteInt32(Records.Count);
        foreach (NoteRecord record in Records.Values)
            record.Serialize(_serializer);

        byte[]? stream = null;
        if (inMemory)
            stream = _serializer?.GetOutgoingStream();

        Changed = false;
        _serializer?.Close();
        return stream;
    }

    internal List<NoteRecord> Sort(SortType type = SortType.ByIndex)
    {
        List<NoteRecord> orderedList = [];

        foreach (NoteRecord record in Records.Values)
            orderedList.Add(record);

        orderedList.Sort(Sortings[type]);

        return orderedList;
    }

    internal bool TestCanCompress()
    {
        if (Changed)
            _canCompress = 0;

        if (_canCompress != 0)
            return _canCompress == 1;

        try
        {
            string? _uuid = UUID.ToString();
            string? _name = Name;
            byte? _structure = Structure;
            int recordCount = 0;

            _serializer?.BeginCompressionTest();

            _serializer?.WriteString(_uuid);
            _serializer?.WriteString(_name);
            _serializer?.WriteByte(_structure ??= 1);
            _serializer?.WriteInt32(Records.Count);
            foreach (NoteRecord record in Records.Values)
                record.Serialize(_serializer);

            _serializer?.EndCompressionTest();

            _uuid = _serializer?.ReadString();
            _name = _serializer?.ReadString();
            _structure = _serializer?.ReadByte();
            recordCount = _serializer?.ReadInt32() ?? 0;
            for (int i = 0; i < recordCount; i++)
                new NoteRecord().Deserialize(_serializer);
        }
        catch (Exception e)
        {
            App.LogException(e);
            _canCompress = -1;
            return false;
        }
        finally
        {
            _serializer?.ClearCompressionTest();
        }

        _canCompress = 1;
        return true;
    }

    internal void UpdateWordPercentages()
    {
        uint total = 0U;
        WordPercentages.Clear();

        foreach (NoteRecord record in Records.Values)
        {
            string recordText = record.ToString();
            var matches = Lowercase().Matches(recordText.ToLowerInvariant());
            foreach (Match m in matches)
            {
                foreach (Group group in m.Groups.Values)
                {
                    WordPercentages.TryAdd(group.Value, 0.0);
                    WordPercentages[group.Value]++;
                    total++;
                }
            }
        }

        foreach (string key in WordPercentages.Keys.ToList())
        {
            double value = WordPercentages[key];
            WordPercentages[key] = 100.0 * value / total;
        }
    }

    [GeneratedRegex(@"(\p{Ll}+)")]
    private partial Regex Lowercase();
}
