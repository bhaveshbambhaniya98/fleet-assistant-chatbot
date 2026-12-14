using System.Runtime.CompilerServices;
using FleetAssistant.Api.AI;
using FleetAssistant.Api.Data;
using FleetAssistant.Api.Entities;
using FleetAssistant.Api.Options;
using FleetAssistant.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace FleetAssistant.Tests;

public class ChatServiceTests
{
    private readonly FleetDbContext _db = new(new DbContextOptionsBuilder<FleetDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Mock<IChatClient> _client = new();
    private readonly List<List<ChatMessage>> _sent = [];
    private readonly User _alice;
    private readonly User _bob;

    public ChatServiceTests()
    {
        _alice = new User { Name = "Alice", Email = "a@x", PasswordHash = "h", Role = Roles.Employee };
        _bob = new User { Name = "Bob", Email = "b@x", PasswordHash = "h", Role = Roles.Employee };
        _db.Users.AddRange(_alice, _bob);
        _db.SaveChanges();
    }

    private readonly DocumentSourceCollector _sources = new();

    private ChatService CreateService() => new(
        _db,
        new ConversationService(_db),
        _client.Object,
        new FleetTools(_db, NullLogger<FleetTools>.Instance),
        new DocumentTools(
            new EmbeddingSearchService(_db, new FakeEmbeddingGenerator(),
                new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()),
                Microsoft.Extensions.Options.Options.Create(new RagOptions())),
            _sources, NullLogger<DocumentTools>.Instance),
        _sources,
        Microsoft.Extensions.Options.Options.Create(new AiOptions { MaxHistoryMessages = 20, RequestTimeoutSeconds = 30 }),
        TimeProvider.System,
        NullLogger<ChatService>.Instance);

    private void Answer(string text) =>
        _client.Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((m, _, _) => _sent.Add(m.ToList()))
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, text)));

    private async Task<int> AskAsync(User user, int? conversationId, string question)
    {
        var service = CreateService();
        var prepared = await service.PrepareAsync(user.Id, conversationId, question, CancellationToken.None);
        await service.CompleteAsync(user.Id, prepared, CancellationToken.None);
        return prepared.ConversationId;
    }

    [Fact]
    public async Task Complete_SavesUserAndAssistantMessages()
    {
        Answer("You used 100 litres.");
        var id = await AskAsync(_alice, null, "  How much diesel did GJ12AB1234 use?  ");

        var conversation = await _db.Conversations.Include(c => c.Messages).SingleAsync(c => c.Id == id);
        Assert.Equal(_alice.Id, conversation.UserId);
        Assert.Equal("How much diesel did GJ12AB1234 use?", conversation.Title);
        Assert.Collection(conversation.Messages.OrderBy(m => m.Id),
            m => { Assert.Equal("user", m.Role); Assert.Equal("How much diesel did GJ12AB1234 use?", m.Content); },
            m => { Assert.Equal("assistant", m.Role); Assert.Equal("You used 100 litres.", m.Content); });
    }

    [Fact]
    public async Task DocumentSourcesFound_AreSavedOnTheAnswer()
    {
        Answer("Only approved pumps may be used.");
        _sources.Add(["Fuel Policy.pdf"]);
        var id = await AskAsync(_alice, null, "What does the fuel policy say?");

        var answer = await _db.Messages.SingleAsync(m => m.ConversationId == id && m.Role == "assistant");
        Assert.Equal("[\"Fuel Policy.pdf\"]", answer.Sources);
    }

    [Fact]
    public async Task Title_IsFirst60Characters()
    {
        Answer("ok");
        var question = new string('q', 100);
        var id = await AskAsync(_alice, null, question);
        Assert.Equal(new string('q', 60), (await _db.Conversations.FindAsync(id))!.Title);
    }

    [Fact]
    public async Task ConversationOwnedByAnotherUser_ThrowsNotFound()
    {
        Answer("ok");
        var id = await AskAsync(_alice, null, "first");

        await Assert.ThrowsAsync<NotFoundException>(() =>
            CreateService().PrepareAsync(_bob.Id, id, "hijack", CancellationToken.None));
        Assert.Equal(2, await _db.Messages.CountAsync());
    }

    [Fact]
    public async Task FollowUp_SendsHistoryWithEarlierToolCalls()
    {
        // First answer: the model called GetFuelUsage, then answered.
        var call = new FunctionCallContent("call_1", "GetFuelUsage",
            new Dictionary<string, object?> { ["vehicleNo"] = "GJ12AB1234", ["fromDate"] = "2026-11-01", ["toDate"] = "2026-11-30" });
        var result = new FunctionResultContent("call_1", new { litres = 100m });
        _client.SetupSequence(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChatResponse([
                new ChatMessage(ChatRole.Assistant, [call]),
                new ChatMessage(ChatRole.Tool, [result]),
                new ChatMessage(ChatRole.Assistant, "100 litres in November."),
            ]))
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, "80 litres in October.")));
        _client.Invocations.Clear();

        var id = await AskAsync(_alice, null, "Diesel for GJ12AB1234 last month?");
        await AskAsync(_alice, id, "and the month before?");

        var second = (IEnumerable<ChatMessage>)_client.Invocations[1].Arguments[0]!;
        var list = second.ToList();
        Assert.Equal(ChatRole.System, list[0].Role);
        Assert.Equal([ChatRole.User, ChatRole.Assistant, ChatRole.Tool, ChatRole.Assistant, ChatRole.User], list.Skip(1).Select(m => m.Role));
        Assert.Equal("Diesel for GJ12AB1234 last month?", list[1].Text);
        var replayedCall = Assert.IsType<FunctionCallContent>(Assert.Single(list[2].Contents));
        Assert.Equal(("call_1", "GetFuelUsage"), (replayedCall.CallId, replayedCall.Name));
        Assert.Equal("2026-11-01", replayedCall.Arguments!["fromDate"]!.ToString());
        var replayedResult = Assert.IsType<FunctionResultContent>(Assert.Single(list[3].Contents));
        Assert.Contains("100", replayedResult.Result!.ToString());
        Assert.Equal("100 litres in November.", list[4].Text);
        Assert.Equal("and the month before?", list[5].Text);
    }

    [Fact]
    public async Task AiFailure_ThrowsUnavailable_AndSavesNoAssistantMessage()
    {
        _client.Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("connection refused"));
        var service = CreateService();
        var prepared = await service.PrepareAsync(_alice.Id, null, "hello", CancellationToken.None);

        await Assert.ThrowsAsync<AiUnavailableException>(() => service.CompleteAsync(_alice.Id, prepared, CancellationToken.None));
        Assert.Equal(["user"], await _db.Messages.Select(m => m.Role).ToListAsync());
    }

    [Fact]
    public async Task Stream_ClientDisconnect_SavesPartialAnswerMarkedInterrupted()
    {
        using var cts = new CancellationTokenSource();
        _client.Setup(c => c.GetStreamingResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Returns((IEnumerable<ChatMessage> _, ChatOptions? _, CancellationToken ct) => Updates(ct));
        var service = CreateService();
        var prepared = await service.PrepareAsync(_alice.Id, null, "hello", CancellationToken.None);

        var received = new List<string>();
        await foreach (var chunk in service.StreamAsync(_alice.Id, prepared, cts.Token))
        {
            received.Add(chunk);
            if (received.Count == 2) cts.Cancel();
        }

        Assert.Equal(["Hello", " there"], received);
        var saved = await _db.Messages.SingleAsync(m => m.Role == "assistant");
        Assert.Equal("Hello there" + ChatService.Interrupted, saved.Content);
    }

    private static async IAsyncEnumerable<ChatResponseUpdate> Updates([EnumeratorCancellation] CancellationToken ct)
    {
        foreach (var text in new[] { "Hello", " there", " never", " sent" })
        {
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            yield return new ChatResponseUpdate(ChatRole.Assistant, text);
        }
    }
}
