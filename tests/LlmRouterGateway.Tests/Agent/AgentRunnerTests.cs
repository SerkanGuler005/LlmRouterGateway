using System.Text.Json;
using LlmRouterGateway.Api.Agent.Interfaces;
using LlmRouterGateway.Api.Agent.Models;
using LlmRouterGateway.Api.Agent.Services;
using LlmRouterGateway.Api.Agent.Tools;
using LlmRouterGateway.Api.Dashboard;
using LlmRouterGateway.Api.Rag.Interfaces;
using LlmRouterGateway.Api.Rag.Models;
using LlmRouterGateway.Application;
using LlmRouterGateway.Domain;
using Xunit;

namespace LlmRouterGateway.Tests.Agent;

public sealed class AgentRunnerTests
{
    private sealed class SequenceRouterService(Func<int, ChatRequest, ChatResponse> responder)
        : ILlmRouterService
    {
        private int _callCount;

        public Task<ChatResponse> RouteAndCompleteAsync(
            ChatRequest request,
            CancellationToken cancellationToken = default)
        {
            _callCount++;
            return Task.FromResult(responder(_callCount, request));
        }
    }

    private sealed class StubRagService(string answer) : IRagService
    {
        public string? LastQuery { get; private set; }

        public Task<IngestDocumentResponse> IngestAsync(
            IngestDocumentRequest request,
            CancellationToken ct = default) =>
            Task.FromResult(new IngestDocumentResponse(request.DocumentId, 1, 5));

        public Task<RagAskResponse> AskAsync(
            RagAskRequest request,
            CancellationToken ct = default)
        {
            LastQuery = request.Query;
            return Task.FromResult(new RagAskResponse(answer, [], "balanced-pro", 12));
        }
    }

    [Fact]
    public async Task RunAsync_WhenModelCallsKnowledgeBaseSearchThenFinal_ShouldExecuteToolAndReturnAnswer()
    {
        var ragService = new StubRagService("Circuit breaker 2 hatadan sonra Open duruma geçer [Kaynak 1].");
        var tools = new IAgentTool[] { new KnowledgeBaseSearchTool(ragService) };
        var registry = new AgentToolRegistry(tools);
        var activityStore = new DashboardActivityStore();

        var router = new SequenceRouterService((call, _) =>
        {
            if (call == 1)
            {
                return new ChatResponse(
                    IsSuccess: true,
                    Content: """{"action":"tool","tool":"knowledge_base_search","arguments":{"query":"circuit breaker eşiği","topK":2,"minScore":0.5}}""",
                    SelectedModelId: "balanced-pro",
                    SelectedTier: ModelTier.BalancedPro,
                    ComplexityScore: 30,
                    RoutingReason: "test-step-1",
                    Attempts: []);
            }

            return new ChatResponse(
                IsSuccess: true,
                Content: """{"action":"final","answer":"Dokümana göre circuit breaker 2 hatadan sonra Open durumuna geçer."}""",
                SelectedModelId: "balanced-pro",
                SelectedTier: ModelTier.BalancedPro,
                ComplexityScore: 30,
                RoutingReason: "test-step-2",
                Attempts: []);
        });

        var runner = new AgentRunner(registry, router, activityStore);
        var result = await runner.RunAsync(new AgentRunRequest(
            Goal: "Circuit breaker ne zaman açılır?",
            TenantId: "demo-tenant",
            TierHint: "balanced-pro",
            MaxSteps: 4));

        Assert.Equal("circuit breaker eşiği", ragService.LastQuery);
        Assert.Equal(2, result.TotalSteps);
        Assert.Equal("knowledge_base_search", result.Steps[0].ToolName);
        Assert.Contains("2 hatadan sonra", result.FinalAnswer);
    }

    [Fact]
    public async Task RunAsync_WhenUnknownToolRequested_ShouldFeedErrorBackAndFinishCleanly()
    {
        var registry = new AgentToolRegistry([]);
        var activityStore = new DashboardActivityStore();

        var router = new SequenceRouterService((call, _) =>
        {
            if (call == 1)
            {
                return new ChatResponse(
                    IsSuccess: true,
                    Content: """{"action":"tool","tool":"non_existent_tool","arguments":{}}""",
                    SelectedModelId: "fast-mini",
                    SelectedTier: ModelTier.FastMini,
                    ComplexityScore: 10,
                    RoutingReason: "test-unknown-tool",
                    Attempts: []);
            }

            return new ChatResponse(
                IsSuccess: true,
                Content: """{"action":"final","answer":"İstenen araç bulunamadı, mevcut bilgiyle yanıt verildi."}""",
                SelectedModelId: "fast-mini",
                SelectedTier: ModelTier.FastMini,
                ComplexityScore: 10,
                RoutingReason: "test-final",
                Attempts: []);
        });

        var runner = new AgentRunner(registry, router, activityStore);
        var result = await runner.RunAsync(new AgentRunRequest("Test", MaxSteps: 3));

        Assert.Equal(2, result.TotalSteps);
        Assert.Contains("bulunamadı", result.Steps[0].ToolOutput);
        Assert.Contains("mevcut bilgiyle", result.FinalAnswer);
    }

    [Fact]
    public async Task RunAsync_WhenMaxStepsReached_ShouldStopGracefully()
    {
        var registry = new AgentToolRegistry([]);
        var activityStore = new DashboardActivityStore();

        var router = new SequenceRouterService((_, _) => new ChatResponse(
            IsSuccess: true,
            Content: """{"action":"tool","tool":"non_existent_tool","arguments":{}}""",
            SelectedModelId: "fast-mini",
            SelectedTier: ModelTier.FastMini,
            ComplexityScore: 10,
            RoutingReason: "loop",
            Attempts: []));

        var runner = new AgentRunner(registry, router, activityStore);
        var result = await runner.RunAsync(new AgentRunRequest("Döngü testi", MaxSteps: 2));

        Assert.Equal(2, result.TotalSteps);
        Assert.NotEmpty(result.FinalAnswer);
    }
}