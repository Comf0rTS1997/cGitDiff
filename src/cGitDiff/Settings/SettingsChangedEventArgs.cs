namespace cGitDiff.Settings;

/// <summary>Names the record type that changed, so a listener reacts only to its own record.</summary>
public sealed class SettingsChangedEventArgs : EventArgs
{
    public SettingsChangedEventArgs(Type recordType)
    {
        RecordType = recordType;
    }

    public Type RecordType { get; }

    public bool Affects<T>()
    {
        return RecordType == typeof(T);
    }
}
