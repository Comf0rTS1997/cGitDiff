using System.Text;

namespace cGitDiff.Core.Git;

/// <summary>One delimited stdout record, valid only until the next MoveNextAsync of the stream that produced it.</summary>
public readonly struct GitRecord
{
    public const byte NulSeparator = 0;

    public GitRecord(ReadOnlyMemory<byte> data)
    {
        Data = data;
    }

    public ReadOnlyMemory<byte> Data { get; }

    public ReadOnlySpan<byte> Span => Data.Span;

    public bool IsEmpty => Data.IsEmpty;

    public string Text => Encoding.UTF8.GetString(Data.Span);

    public static string Decode(ReadOnlySpan<byte> field)
    {
        return Encoding.UTF8.GetString(field);
    }

    public FieldEnumerator Fields(byte separator)
    {
        return new FieldEnumerator(Data.Span, separator);
    }

    public FieldEnumerator NulFields()
    {
        return new FieldEnumerator(Data.Span, NulSeparator);
    }

    /// <summary>Walks the separator-delimited fields of a record without allocating.</summary>
    public ref struct FieldEnumerator
    {
        private readonly byte separator;
        private ReadOnlySpan<byte> remaining;
        private bool finished;

        public FieldEnumerator(ReadOnlySpan<byte> data, byte separator)
        {
            remaining = data;
            this.separator = separator;
            Current = default;
            finished = false;
        }

        public ReadOnlySpan<byte> Current { get; private set; }

        public readonly FieldEnumerator GetEnumerator()
        {
            return this;
        }

        public bool MoveNext()
        {
            if (finished)
            {
                return false;
            }

            int index = remaining.IndexOf(separator);

            if (index < 0)
            {
                Current = remaining;
                remaining = default;
                finished = true;
                return true;
            }

            Current = remaining[..index];
            remaining = remaining[(index + 1)..];
            return true;
        }
    }
}
