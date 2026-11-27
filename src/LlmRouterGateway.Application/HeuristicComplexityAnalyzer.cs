using System.Globalization;
using System.Text.RegularExpressions;
using LlmRouterGateway.Domain;

namespace LlmRouterGateway.Application;

public sealed partial class HeuristicComplexityAnalyzer : IComplexityAnalyzer
{
    private static readonly string[] HighComplexityKeywords =
    [
        "analiz", "karşılaştır", "karsilastir", "mimari", "tasarla",
        "adım adım", "adim adim", "neden", "nasıl", "nasil", "strateji",
        "hata ayıkla", "hata ayikla", "optimize", "derinlemesine", "özetle", "ozetle"
    ];

    private static readonly string[] HeavyScopeKeywords =
    [
        "nutuk", "kitap", "rapor", "şartname", "sartname", "mevzuat",
        "tüm", "tum", "kapsamlı", "kapsamli", "bütünü", "butunu"
    ];

    public (int Score, string Reason) Analyze(ChatRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var rawPrompt = request.Prompt ?? string.Empty;
        var cleanedPrompt = NormalizeNoise(rawPrompt);
        var normalized = cleanedPrompt.ToLower(CultureInfo.GetCultureInfo("tr-TR"));
        var taskType = request.TaskType?.Trim().ToLowerInvariant();

        var words = cleanedPrompt.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var meaningfulWords = words.Where(IsMeaningfulWord).ToList();
        var noiseRatio = words.Length == 0
            ? 1.0
            : 1.0 - (double)meaningfulWords.Count / words.Length;
        var isNoisyInput = words.Length >= 4 && noiseRatio >= 0.5;

        var score = 10;
        var reasons = new List<string>();

        if (cleanedPrompt.Length > 1200)
        {
            score += 35;
            reasons.Add("uzun prompt (>1200 karakter)");
        }
        else if (cleanedPrompt.Length > 400)
        {
            score += 20;
            reasons.Add("orta uzunlukta prompt (>400 karakter)");
        }
        else
        {
            reasons.Add("kısa prompt");
        }

        if (taskType is "classify" or "extract_json" or "short_qa" or "format")
        {
            score -= 10;
            reasons.Add($"hafif görev ({taskType})");
        }
        else if (taskType is "reasoning" or "architecture" or "code_review" or "deep_summary")
        {
            score += 30;
            reasons.Add($"ağır görev ({taskType})");
        }

        if (!isNoisyInput && HighComplexityKeywords.Any(k => normalized.Contains(k, StringComparison.Ordinal)))
        {
            score += 25;
            reasons.Add("analiz/muhakeme/özet sinyali");
        }

        if (!isNoisyInput && HeavyScopeKeywords.Any(k => normalized.Contains(k, StringComparison.Ordinal)))
        {
            score += 30;
            reasons.Add("geniş kapsam sinyali"); 
        }

        if (!isNoisyInput && (cleanedPrompt.Contains("```", StringComparison.Ordinal) || cleanedPrompt.Contains('{', StringComparison.Ordinal)))
        {
            score += 15;
            reasons.Add("kod/yapılandırılmış içerik");
        }

        if (isNoisyInput)
        {
            score = Math.Min(score, 30);
            reasons.Add("gürültülü girdi koruması (hızlı sınır)");
        }
        else if (meaningfulWords.Count == 0)
        {
            score = Math.Min(score, 20);
            reasons.Add("anlamlı kelime az (hızlı sınır)");
        }

        var clamped = Math.Clamp(score, 0, 100);
        var reasonText = reasons.Count > 0 ? string.Join(", ", reasons) : "varsayılan profil";
        return (clamped, $"{reasonText} (skor: {clamped})");
    }

    private static string NormalizeNoise(string input)
    {
        var collapsedRepeats = RepeatedCharRegex().Replace(input, "$1$1");
        var collapsedWhitespace = MultiWhitespaceRegex().Replace(collapsedRepeats, " ");
        return collapsedWhitespace.Trim();
    }

    private static bool IsMeaningfulWord(string word)
    {
        var lettersOnly = word.Where(char.IsLetter).ToArray();
        if (lettersOnly.Length < 2)
        {
            return false;
        }

        var distinctLetters = lettersOnly.Select(char.ToLowerInvariant).Distinct().Count();
        return distinctLetters >= 2;
    }

    [GeneratedRegex(@"(.)\1{3,}", RegexOptions.Compiled)]
    private static partial Regex RepeatedCharRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex MultiWhitespaceRegex();
}