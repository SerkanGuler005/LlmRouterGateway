using LlmRouterGateway.Api.Rag.Models;

namespace LlmRouterGateway.Api.Rag.Prompts;

public sealed class RagPromptBuilder
{
    public const string DefaultSystemPrompt = """
        Sen yalnızca aşağıda verilen [KAYNAK] bloklarındaki bilgileri kullanarak yanıt veren bir asistansın.
        Kaynaklarda yer almayan hiçbir bilgiyi tahmin etme veya uydurma.
        Yanıtında kullandığın bilgileri [Kaynak 1], [Kaynak 2] şeklinde referans ver.
        """;

    public string BuildPrompt(string query, IReadOnlyList<ScoredChunk> chunks, string? systemPrompt = null)
    {
        var effectiveSystem = string.IsNullOrWhiteSpace(systemPrompt)
            ? DefaultSystemPrompt
            : systemPrompt;

        var contextBlock = string.Join(
            "\n\n",
            chunks.Select((item, index) =>
                $"[Kaynak {index + 1}] (Skor: {item.Score:F2}, Doc: {item.Chunk.DocumentId}):\n{item.Chunk.Content}"));

        return $"{effectiveSystem}\n\n{contextBlock}\n\nSoru: {query}";
    }
}