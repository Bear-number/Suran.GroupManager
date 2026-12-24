using System;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Alife.Framework;

namespace Suran.GroupManager;

/// <summary>反射接入宿主里已加载的 QQ 聊天插件（Suran.QChat 或 Alife.Function.QChat）的连接。</summary>
static class QChatBridge
{
    static readonly string[] ServiceTypeNames =
    [
        "Suran.QChat.QChatService",
        "Alife.Function.QChat.QChatService",
    ];

    /// <summary>当前角色的 QQ 聊天连接；两个插件都没启用或连接还没建好时返回 null。</summary>
    public static object? FindClient(ChatActivity? activity)
    {
        if (activity == null)
            return null;
        try
        {
            foreach (string typeName in ServiceTypeNames)
            {
                foreach (object instance in activity.Container.Instances)
                {
                    if (instance.GetType().FullName != typeName)
                        continue;
                    object? client = ReadClient(instance);
                    if (client != null)
                        return client;
                }
            }
        }
        catch (Exception)
        {
            // 反射失败按没有连接处理
        }
        return null;
    }

    static object? ReadClient(object service)
    {
        Type type = service.GetType();
        if (type.GetProperty("PrimaryClient", BindingFlags.Public | BindingFlags.Instance)?.GetValue(service) is { } primary)
            return primary;
        FieldInfo? field = type.GetField("oneBotClient", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? type.GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
                .FirstOrDefault(f => f.FieldType.Name == "OneBotClient");
        return field?.GetValue(service);
    }

    public static bool IsConnected(object client)
    {
        try
        {
            return client.GetType().GetProperty("IsConnected", BindingFlags.Public | BindingFlags.Instance)?.GetValue(client) is true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>调用 OneBot 动作并返回 data；失败抛异常。</summary>
    public static async Task<T> CallAsync<T>(object client, string action, object? parameters = null)
    {
        MethodInfo method = client.GetType()
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(m => m.Name == "CallActionAsync" && m.IsGenericMethodDefinition && m.GetParameters().Length >= 2)
            ?? throw new InvalidOperationException("QQ 聊天连接没有 CallActionAsync");
        object? taskObject;
        try
        {
            MethodInfo generic = method.MakeGenericMethod(typeof(T));
            ParameterInfo[] genericParameters = generic.GetParameters();
            object?[] arguments = new object?[genericParameters.Length];
            arguments[0] = action;
            arguments[1] = parameters;
            for (int index = 2; index < genericParameters.Length; index++)
                arguments[index] = genericParameters[index].HasDefaultValue ? genericParameters[index].DefaultValue : Type.Missing;
            taskObject = generic.Invoke(client, arguments);
        }
        catch (TargetInvocationException invocationError) when (invocationError.InnerException != null)
        {
            throw invocationError.InnerException;
        }
        if (taskObject is not Task task)
            throw new InvalidOperationException("QQ 聊天动作调用返回类型不匹配");
        await task.ConfigureAwait(false);
        return task.GetType().GetProperty("Result")?.GetValue(task) is T result ? result : default!;
    }

    /// <summary>调用 OneBot 动作并返回原始响应 JSON（包括失败响应）。</summary>
    public static async Task<string> CallRawAsync(object client, string action, JsonObject parameters)
    {
        MethodInfo? rawMethod = client.GetType().GetMethod("CallActionRawAsync", BindingFlags.Public | BindingFlags.Instance);
        if (rawMethod != null)
        {
            object? taskObject;
            try
            {
                taskObject = rawMethod.Invoke(client, new object?[] { action, parameters.DeepClone() });
            }
            catch (TargetInvocationException invocationError) when (invocationError.InnerException != null)
            {
                throw invocationError.InnerException;
            }
            if (taskObject is not Task<string> rawTask)
                throw new InvalidOperationException("QQ 聊天动作调用返回类型不匹配");
            return await rawTask.ConfigureAwait(false);
        }

        // 官方 Alife.Function.QChat 只有 CallActionAsync<T>，失败时抛异常：还原成同形状的响应 JSON
        try
        {
            JsonElement data = await CallAsync<JsonElement>(client, action, parameters.DeepClone()).ConfigureAwait(false);
            JsonObject response = new() { ["status"] = "ok", ["retcode"] = 0 };
            response["data"] = data.ValueKind == JsonValueKind.Undefined ? null : JsonNode.Parse(data.GetRawText());
            return response.ToJsonString();
        }
        catch (Exception callError)
        {
            Match match = Regex.Match(callError.Message, @"^调用失败 \(RetCode: (-?\d+)\) - (.*)$", RegexOptions.Singleline);
            JsonObject response = new() { ["status"] = "failed" };
            if (match.Success)
            {
                response["retcode"] = int.Parse(match.Groups[1].Value);
                response["message"] = match.Groups[2].Value;
            }
            else
            {
                response["retcode"] = -1;
                response["message"] = callError.Message;
            }
            return response.ToJsonString();
        }
    }

    /// <summary>为 EventReceived 生成转发委托，把事件的 RawJson 交给回调。</summary>
    public static Delegate CreateEventHandler(object client, Action<string> callback)
    {
        EventInfo eventInfo = client.GetType().GetEvent("EventReceived", BindingFlags.Public | BindingFlags.Instance)
            ?? throw new InvalidOperationException("QQ 聊天连接没有 EventReceived 事件");
        Type delegateType = eventInfo.EventHandlerType!;
        ParameterExpression eventParameter = Expression.Parameter(delegateType.GetGenericArguments()[0], "ev");
        MemberExpression rawJson = Expression.Property(eventParameter, "RawJson");
        Expression body = Expression.IfThen(
            Expression.NotEqual(rawJson, Expression.Constant(null, typeof(string))),
            Expression.Call(Expression.Constant(callback), typeof(Action<string>).GetMethod("Invoke")!, rawJson));
        return Expression.Lambda(delegateType, body, eventParameter).Compile();
    }

    public static void AddEventHandler(object client, Delegate handler) =>
        client.GetType().GetEvent("EventReceived", BindingFlags.Public | BindingFlags.Instance)?.AddEventHandler(client, handler);

    public static void RemoveEventHandler(object client, Delegate? handler)
    {
        if (handler == null)
            return;
        try
        {
            client.GetType().GetEvent("EventReceived", BindingFlags.Public | BindingFlags.Instance)?.RemoveEventHandler(client, handler);
        }
        catch (Exception)
        {
            // 连接已被宿主销毁
        }
    }
}
