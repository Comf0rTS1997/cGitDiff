using System.Text;
using cGitDiff.Core.History;

namespace cGitDiff.Tests.History;

/// <summary>Writes a laid-out row as text such as "n0 | T1 I0>0 O0>1" so golden expectations stay readable.</summary>
public static class HistoryLayoutDescriber
{
    public static string Describe(HistoryGraphLayout layout, int row)
    {
        HistoryGraphRow view = layout.GetRow(row);
        var text = new StringBuilder();
        text.Append('n').Append(view.NodeLane).Append(" |");

        foreach (HistoryGraphSegment segment in view.Segments)
        {
            text.Append(' ').Append(Letter(segment.Kind)).Append(segment.From);

            if (segment.Kind is HistoryGraphSegmentKind.Incoming or HistoryGraphSegmentKind.Outgoing)
            {
                text.Append('>').Append(segment.To);
            }
        }

        return text.ToString();
    }

    public static string[] DescribeAll(HistoryGraphLayout layout)
    {
        return Enumerable.Range(0, layout.RowCount).Select(row => Describe(layout, row)).ToArray();
    }

    private static char Letter(HistoryGraphSegmentKind kind)
    {
        return kind switch
        {
            HistoryGraphSegmentKind.Through => 'T',
            HistoryGraphSegmentKind.Incoming => 'I',
            HistoryGraphSegmentKind.Outgoing => 'O',
            HistoryGraphSegmentKind.CollapsedEnd => 'E',
            HistoryGraphSegmentKind.CollapsedStart => 'S',
            _ => 'R',
        };
    }
}
