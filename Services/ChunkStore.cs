using System.IO;
using System.Text.Json;

namespace SentenceGym;

/// <summary>
/// 拆句数据的唯一入口：读取 Resources/chunks.json（由 pipeline/chunk_all.py → gen_chunks_resource.py 生成）。
/// 页面只从这里取数据，保证「课程 / 课程库 / 拆句」三处用同一套切块与骨架。
/// </summary>
public static class ChunkStore
{
    private static ChunkData? _data;

    public static ChunkData Data => _data ??= Load();

    public static bool Available => Data.Sentences.Count > 0;

    public static IReadOnlyList<ChunkSentence> All => Data.Sentences;

    public static IReadOnlyList<ChunkBlock> Blocks => Data.Blocks;

    public static IReadOnlyList<ChunkSkeleton> Skeletons => Data.Skeletons;

    public static IEnumerable<ChunkSentence> OfDeck(string deckId) =>
        Data.Sentences.Where(s => s.Deck == deckId);

    public static IEnumerable<ChunkBlock> BlocksOfRole(string role) =>
        Data.Blocks.Where(b => b.Role == role);

    public static IEnumerable<ChunkSentence> SiblingsOf(ChunkSentence sentence, int count = 4) =>
        Data.Sentences.Where(s => s.Sk == sentence.Sk && !ReferenceEquals(s, sentence)).Take(count);

    public static string RoleName(string role) => role switch
    {
        "who" => "主语",
        "verb" => "谓语",
        "obj" => "宾语",
        "comp" => "补语",
        "manner" => "方式",
        "place" => "地点",
        "time" => "时间",
        _ => role
    };

    public static readonly string[] RoleOrder = { "who", "verb", "obj", "comp", "manner", "place", "time" };

    private static ChunkData Load()
    {
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Resources", "chunks.json");
            if (!File.Exists(path)) return new ChunkData();
            var data = JsonSerializer.Deserialize<ChunkData>(File.ReadAllText(path));
            return data ?? new ChunkData();
        }
        catch
        {
            return new ChunkData();
        }
    }
}
