using System.Numerics;

namespace cGitDiff.Core.History;

/// <summary>A growable set of row indices stored as bits, with the member count kept up to date.</summary>
public sealed class HistoryGlobalBitSet
{
    private const int BitsPerWord = 64;
    private const int WordShift = 6;
    private const int BitMask = BitsPerWord - 1;
    private const int InitialWords = 16;

    private ulong[] words = new ulong[InitialWords];
    private int count;

    public int Count => count;

    public bool this[int index]
    {
        get
        {
            int word = index >> WordShift;
            return word < words.Length && (words[word] & (1UL << (index & BitMask))) != 0;
        }
    }

    public void Add(int index)
    {
        EnsureWord(index >> WordShift);
        ref ulong word = ref words[index >> WordShift];
        ulong bit = 1UL << (index & BitMask);

        if ((word & bit) == 0)
        {
            word |= bit;
            count++;
        }
    }

    public void Remove(int index)
    {
        int wordIndex = index >> WordShift;

        if (wordIndex >= words.Length)
        {
            return;
        }

        ulong bit = 1UL << (index & BitMask);

        if ((words[wordIndex] & bit) != 0)
        {
            words[wordIndex] &= ~bit;
            count--;
        }
    }

    public void Clear()
    {
        Array.Clear(words);
        count = 0;
    }

    /// <summary>Calls back for every member in ascending order.</summary>
    public void ForEach(Action<int> visit)
    {
        for (int w = 0; w < words.Length; w++)
        {
            for (ulong bits = words[w]; bits != 0; bits &= bits - 1)
            {
                visit((w << WordShift) + BitOperations.TrailingZeroCount(bits));
            }
        }
    }

    public int[] ToArray()
    {
        var result = new int[count];
        int next = 0;

        for (int w = 0; w < words.Length; w++)
        {
            for (ulong bits = words[w]; bits != 0; bits &= bits - 1)
            {
                result[next++] = (w << WordShift) + BitOperations.TrailingZeroCount(bits);
            }
        }

        return result;
    }

    private void EnsureWord(int wordIndex)
    {
        if (wordIndex >= words.Length)
        {
            Array.Resize(ref words, Math.Max(words.Length * 2, wordIndex + 1));
        }
    }
}
