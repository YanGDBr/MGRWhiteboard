using System.Globalization;

using MGR.Recognition.Evaluation;

namespace MGR.InkRecorder;

internal static class RecorderFiles
{
    public const string ScribblePrompt = "rabisco";

    private static readonly string[] DefaultPrompts =
    [
        "x^{2}+2x=3", @"\frac{1}{2}", "2×3", @"x=\frac{3}{4}", "2⇌3", "x^{2}", "7+8=15",
        "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", ScribblePrompt,
    ];

    public static string FindSamplesDirectory()
    {
        foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "MGRWhiteboard.slnx")))
                {
                    return Path.Combine(directory.FullName, "data", "samples");
                }
            }
        }

        return Path.Combine(Environment.CurrentDirectory, "data", "samples");
    }

    public static IReadOnlyList<string> LoadPrompts(string directory)
    {
        string path = Path.Combine(directory, "prompts.txt");
        try
        {
            return [.. File.ReadLines(path).Select(line => line.Trim()).Where(line => line.Length > 0)];
        }
        catch (FileNotFoundException)
        {
            return DefaultPrompts;
        }
        catch (DirectoryNotFoundException)
        {
            return DefaultPrompts;
        }
    }

    public static void Save(InkSample sample, string directory)
    {
        string split = sample.Split switch
        {
            SampleSplit.Train => "train",
            SampleSplit.Validation => "validation",
            SampleSplit.Test => "test",
            _ => throw new ArgumentOutOfRangeException(nameof(sample)),
        };

        string folder = Path.Combine(directory, split);
        string staging = Path.Combine(folder, $"{Guid.NewGuid():N}.tmp");
        try
        {
            InkSampleStore.Save(sample, staging);

            // Publica o JSON completo sem sobrescrever outra amostra do mesmo segundo.
            DateTimeOffset timestamp = sample.CreatedAt;
            while (true)
            {
                string name = string.Create(CultureInfo.InvariantCulture, $"{sample.Writer}-{timestamp:yyyyMMdd-HHmmss}.json");
                string path = Path.Combine(folder, name);
                try
                {
                    File.Move(staging, path);
                    return;
                }
                catch (IOException) when (File.Exists(path))
                {
                    timestamp = timestamp.AddSeconds(1);
                }
            }
        }
        finally
        {
            if (File.Exists(staging))
            {
                File.Delete(staging);
            }

            if (File.Exists(staging + ".tmp"))
            {
                File.Delete(staging + ".tmp");
            }
        }
    }
}