using LlmRouterGateway.Application;
using LlmRouterGateway.Domain;
using LlmRouterGateway.Infrastructure;
using Microsoft.Extensions.Time.Testing;

namespace LlmRouterGateway.Tests;

public sealed class RouterAndResilienceTests
{
    [Fact]
    public void Analyzer_Should_Keep_Short_Simple_Prompt_In_Fast_Band()
    {
        var analyzer = new HeuristicComplexityAnalyzer();
        var request = new ChatRequest("tenant-1", "Selam, naber?");

        var (score, _) = analyzer.Analyze(request);

        Assert.True(score < 35);
    }

    [Fact]
    public void Analyzer_Should_Score_Nutuk_Summary_High()
    {
        var analyzer = new HeuristicComplexityAnalyzer();
        var request = new ChatRequest("tenant-1", "nutuk u özetle");

        var (score, _) = analyzer.Analyze(request);

        Assert.True(score >= 65);
    }

    [Fact]
    public void Analyzer_Should_Guard_Against_Whitespace_And_Noise()
    {
        var analyzer = new HeuristicComplexityAnalyzer();
        var noisyPrompt = new string(' ', 600) + "asdf qwer zxcv aaaaa bbbbb ccccc ddddd";
        var request = new ChatRequest("tenant-1", noisyPrompt);

        var (score, _) = analyzer.Analyze(request);

        Assert.True(score <= 30);
    }

    [Fact]
    public async Task Router_Should_Fallback_When_Primary_Fails()
    {
        var models = DefaultModelCatalog.CreateDefaultModels();
        var provider = new SimulatedModelProviderClient(models.Select(m => m.ModelId));
        provider.SetForcedError("fast-mini", "503");

        var breaker = new InMemoryCircuitBreakerService(failureThreshold: 2, openDuration: TimeSpan.FromSeconds(20));
        var policy = new TieredRoutingPolicy(new HeuristicComplexityAnalyzer());
        var router = new LlmRouterService(policy, breaker, [provider], models);

        var response = await router.RouteAndCompleteAsync(new ChatRequest("tenant-1", "Selam"));

        Assert.True(response.IsSuccess);
        Assert.NotEqual("fast-mini", response.SelectedModelId);
        Assert.Equal(2, response.Attempts.Count);
        Assert.False(response.Attempts[0].Succeeded);
        Assert.True(response.Attempts[1].Succeeded);
    }

    [Fact]
    public async Task CircuitBreaker_Should_Open_And_Recover_After_HalfOpen_Trial()
    {
        var fakeTime = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var models = DefaultModelCatalog.CreateDefaultModels();
        var provider = new SimulatedModelProviderClient(models.Select(m => m.ModelId));
        provider.SetForcedError("fast-mini", "429");

        var breaker = new InMemoryCircuitBreakerService(failureThreshold: 2, openDuration: TimeSpan.FromSeconds(15));
        var policy = new TieredRoutingPolicy(new HeuristicComplexityAnalyzer());
        var router = new LlmRouterService(policy, breaker, [provider], models, fakeTime);

        _ = await router.RouteAndCompleteAsync(new ChatRequest("tenant-1", "Kisa soru 1"));
        _ = await router.RouteAndCompleteAsync(new ChatRequest("tenant-1", "Kisa soru 2"));

        var openSnap = breaker.GetAllSnapshots(fakeTime.GetUtcNow()).Single(s => s.ModelId == "fast-mini");
        Assert.Equal(CircuitStatus.Open, openSnap.Status);

        var thirdResponse = await router.RouteAndCompleteAsync(new ChatRequest("tenant-1", "Kisa soru 3"));
        Assert.True(thirdResponse.Attempts[0].SkippedByCircuitBreaker);

        provider.SetForcedError("fast-mini", null);
        fakeTime.Advance(TimeSpan.FromSeconds(16));

        var fourthResponse = await router.RouteAndCompleteAsync(new ChatRequest("tenant-1", "Kisa soru 4"));
        Assert.True(fourthResponse.IsSuccess);
        Assert.Equal("fast-mini", fourthResponse.SelectedModelId);

        var closedSnap = breaker.GetAllSnapshots(fakeTime.GetUtcNow()).Single(s => s.ModelId == "fast-mini");
        Assert.Equal(CircuitStatus.Closed, closedSnap.Status);
    }
}
