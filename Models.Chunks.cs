namespace SentenceGym;

/// <summary>一个意群块：文本 + 角色（who/verb/obj/comp/manner/place/time）。</summary>
public class ChunkPart
{
    public string Text { get; set; } = "";
    public string Role { get; set; } = "";
}

/// <summary>一句可拆的课程句（由 pipeline 统一切块生成）。</summary>
public class ChunkSentence
{
    public string En { get; set; } = "";
    public string Zh { get; set; } = "";
    public string Deck { get; set; } = "";
    public string DeckTitle { get; set; } = "";
    public string Sk { get; set; } = "";
    public List<ChunkPart> Chunks { get; set; } = new();

    public bool Structured => Sk != "complex" && Chunks.Count >= 2;
}

/// <summary>积木仓库里的一块（按全库出现次数排序）。</summary>
public class ChunkBlock
{
    public string En { get; set; } = "";
    public string Role { get; set; } = "";
    public int N { get; set; }
    public int Decks { get; set; }
}

/// <summary>由数据自动归纳出的骨架。</summary>
public class ChunkSkeleton
{
    public string Sk { get; set; } = "";
    public string Name { get; set; } = "";
    public int Count { get; set; }
}

public class ChunkData
{
    public List<ChunkSentence> Sentences { get; set; } = new();
    public List<ChunkBlock> Blocks { get; set; } = new();
    public List<ChunkSkeleton> Skeletons { get; set; } = new();
    public ChunkStats Stats { get; set; } = new();
}

public class ChunkStats
{
    public int total { get; set; }
    public int structured { get; set; }
    public int complex { get; set; }
    public int blocks { get; set; }
    public int skeletons { get; set; }
}
