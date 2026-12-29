using System.Runtime.CompilerServices;
using System.Text.Json;
using CJCore.LLM.Abstractions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Core = CJCore.LLM.Abstractions;
using Meai = Microsoft.Extensions.AI;

namespace CJ.Plug.AIChat.Services;

/// <summary>
/// MEAI <see cref="Meai.IChatClient"/> 适配器：把 CJ.Plug.AIChat 的对话出站统一收敛到
/// CJCore <see cref="ILLMChatService"/>（唯一模型配置真源 = LLM_* 表），不再硬编码
/// Ollama localhost:11434 / qwen3:4b。本地向量库与 embedding 能力保持不变。
/// <para>Singleton 服务按请求开 Scope 解析 Scoped <see cref="ILLMChatService"/>，避免 captive dependency。</para>
/// </summary>
public sealed class CoreLlmChatClientAdapter(
    IServiceScopeFactory scopes,
    ILogger<CoreLlmChatClientAdapter> logger) : Meai.IChatClient
{
    private const int MaxToolRounds = 8;

    public async Task<Meai.ChatResponse> GetResponseAsync(
        IEnumerable<Meai.ChatMessage> messages,
        Meai.ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var coreMessages = ToCoreMessages(messages);
        var functions = ToFunctions(options).ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
        var tools = functions.Values
            .Select(f => new ToolDefinition
            {
                Name = f.Name,
                Description = f.Description ?? string.Empty,
                ParametersJson = f.JsonSchema.ValueKind == JsonValueKind.Object
                    ? f.JsonSchema.GetRawText()
                    : "{\"type\":\"object\",\"properties\":{}}"
            })
            .ToList();

        using var scope = scopes.CreateScope();
        var chat = scope.ServiceProvider.GetRequiredService<ILLMChatService>();

        for (var round = 0; round < MaxToolRounds; round++)
        {
            var request = new ChatRequest { Messages = coreMessages };
            if (options?.ResponseFormat is Meai.ChatResponseFormatJson jsonFormat)
            {
                request.JsonMode = true;
                if (jsonFormat.Schema is { ValueKind: not JsonValueKind.Undefined } schema)
                    request.JsonSchema = schema.GetRawText();
            }
            else if (tools.Count > 0)
            {
                request.Tools = tools;
                request.ToolChoice = "auto";
            }

            var response = await chat.CompleteAsync(request, cancellationToken);
            if (!response.IsSuccess)
                throw new InvalidOperationException($"CJCore LLM 调用失败：{response.Error ?? "未知错误"}");

            if (response.ToolCalls is { Count: > 0 } && tools.Count > 0)
            {
                coreMessages.Add(new Core.ChatMessage
                {
                    Role = "assistant",
                    Content = response.Content,
                    ToolCalls = response.ToolCalls
                });

                foreach (var call in response.ToolCalls)
                {
                    if (!functions.TryGetValue(call.Name, out var fn))
                    {
                        coreMessages.Add(new Core.ChatMessage
                        {
                            Role = "tool",
                            ToolCallId = call.Id,
                            Name = call.Name,
                            Content = $"未找到工具：{call.Name}"
                        });
                        continue;
                    }

                    Dictionary<string, object?>? args = null;
                    try
                    {
                        args = JsonSerializer.Deserialize<Dictionary<string, object?>>(
                            string.IsNullOrWhiteSpace(call.ArgumentsJson) ? "{}" : call.ArgumentsJson);
                    }
                    catch (JsonException ex)
                    {
                        logger.LogWarning(ex, "[AIChat] 工具 {Tool} 参数解析失败", call.Name);
                    }

                    object? result;
                    try
                    {
                        result = await fn.InvokeAsync(new AIFunctionArguments(args), cancellationToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogWarning(ex, "[AIChat] 工具 {Tool} 执行失败", call.Name);
                        result = $"工具执行失败：{ex.Message}";
                    }

                    coreMessages.Add(new Core.ChatMessage
                    {
                        Role = "tool",
                        ToolCallId = call.Id,
                        Name = call.Name,
                        Content = result is string text ? text : JsonSerializer.Serialize(result)
                    });
                }

                continue;
            }

            return new Meai.ChatResponse(new Meai.ChatMessage(Meai.ChatRole.Assistant, response.Content));
        }

        throw new InvalidOperationException($"CJCore LLM 工具循环超过 {MaxToolRounds} 轮，已中止");
    }

    public async IAsyncEnumerable<Meai.ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<Meai.ChatMessage> messages,
        Meai.ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // 带工具调用时走非流式工具循环分支，保证 function calling 语义不丢；
        // 纯对话走 CJCore 流式出站，保持 token 级实时呈现。
        if (ToFunctions(options).Any())
        {
            var response = await GetResponseAsync(messages, options, cancellationToken);
            yield return new Meai.ChatResponseUpdate(Meai.ChatRole.Assistant, response.Text);
            yield break;
        }

        using var scope = scopes.CreateScope();
        var chat = scope.ServiceProvider.GetRequiredService<ILLMChatService>();
        await foreach (var chunk in chat.CompleteStreamingAsync(ToCoreMessages(messages), cancellationToken))
        {
            yield return new Meai.ChatResponseUpdate(Meai.ChatRole.Assistant, chunk);
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceType == typeof(Meai.ChatClientMetadata)
            ? new Meai.ChatClientMetadata("CJCore-LLM")
            : null;

    public void Dispose() { }

    private static List<Core.ChatMessage> ToCoreMessages(IEnumerable<Meai.ChatMessage> messages)
    {
        var result = new List<Core.ChatMessage>();
        foreach (var m in messages)
        {
            var core = new Core.ChatMessage
            {
                Role = m.Role == Meai.ChatRole.System ? "system"
                    : m.Role == Meai.ChatRole.Tool ? "tool"
                    : m.Role == Meai.ChatRole.User ? "user"
                    : "assistant",
                Content = m.Text ?? string.Empty
            };

            var toolResult = m.Contents.OfType<Meai.FunctionResultContent>().FirstOrDefault();
            if (toolResult is not null)
            {
                core.ToolCallId = toolResult.CallId;
                core.Content = toolResult.Result is string text
                    ? text
                    : toolResult.Result is null ? string.Empty : JsonSerializer.Serialize(toolResult.Result);
            }

            var calls = m.Contents.OfType<Meai.FunctionCallContent>().ToList();
            if (calls.Count > 0)
            {
                core.ToolCalls = calls.Select(c => new ToolCall
                {
                    Id = c.CallId,
                    Name = c.Name,
                    ArgumentsJson = c.Arguments is null
                        ? "{}"
                        : JsonSerializer.Serialize(c.Arguments)
                }).ToList();
            }

            result.Add(core);
        }

        return result;
    }

    private static IEnumerable<AIFunction> ToFunctions(Meai.ChatOptions? options)
        => options?.Tools?.OfType<AIFunction>() ?? [];
}
