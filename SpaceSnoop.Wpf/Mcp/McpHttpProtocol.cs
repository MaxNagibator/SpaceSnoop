using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using System.Collections.Specialized;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SpaceSnoop.Wpf.Mcp;

internal static class McpHttpProtocol
{
    private const string VersionHeader = "Mcp-Protocol-Version";
    internal const string PerRequestVersion = "2026-07-28";

    internal static JsonRpcErrorDetail? Validate(NameValueCollection headers, JsonRpcMessage message)
    {
        var version = headers[VersionHeader];
        if (version is not (null or "2024-11-05" or "2025-03-26" or "2025-06-18" or "2025-11-25" or PerRequestVersion))
        {
            return new()
            {
                Code = (int)McpErrorCode.UnsupportedProtocolVersion,
                Message = "Unsupported Mcp-Protocol-Version.",
                Data = JsonSerializer.SerializeToNode(new UnsupportedProtocolVersionErrorData
                {
                    Requested = version,
                    Supported = [PerRequestVersion],
                }, McpJsonUtilities.ProtocolOptions),
            };
        }

        if (version is not null)
        {
            if (message is JsonRpcRequest { Method: RequestMethods.Initialize } init
                && Text(init.Params, "protocolVersion") is { } requested && requested != version)
            {
                return Error(McpErrorCode.HeaderMismatch, "Mcp-Protocol-Version does not match params.protocolVersion.");
            }

            message.Context = new() { ProtocolVersion = version };
        }

        if (version != PerRequestVersion)
        {
            return headers["Mcp-Session-Id"] is null ? null : Error(McpErrorCode.InvalidRequest, "This server does not use MCP sessions.");
        }

        return message switch
        {
            JsonRpcRequest request => ValidateRouting(headers, request.Method, request.Params, true),
            JsonRpcNotification notification => ValidateRouting(headers, notification.Method, notification.Params, false),
            _ => null,
        };
    }

    private static JsonRpcErrorDetail? ValidateRouting(NameValueCollection headers, string method, JsonNode? parameters, bool isRequest)
    {
        var metadata = (parameters as JsonObject)?["_meta"] as JsonObject;
        var version = Text(metadata, MetaKeys.ProtocolVersion);
        if (isRequest && string.IsNullOrEmpty(version))
        {
            return Error(McpErrorCode.InvalidParams, $"Missing _meta/{MetaKeys.ProtocolVersion}.");
        }

        if (version is not null && version != PerRequestVersion)
        {
            return Error(McpErrorCode.HeaderMismatch, "Mcp-Protocol-Version does not match the request metadata.");
        }

        if (headers["Mcp-Method"]?.Trim() != method)
        {
            return Error(McpErrorCode.HeaderMismatch, "Mcp-Method is required and must match the JSON-RPC method.");
        }

        var field = method switch
        {
            RequestMethods.ToolsCall or RequestMethods.PromptsGet => "name",
            RequestMethods.ResourcesRead => "uri",
            _ => null,
        };
        if (field is not null)
        {
            var name = headers["Mcp-Name"]?.Trim();
            if (string.IsNullOrEmpty(name) || name.Any(static ch => ch is < ' ' or > '~')
                || McpHeaderEncoder.DecodeValue(name) is not { } decoded || decoded != Text(parameters, field))
            {
                return Error(McpErrorCode.HeaderMismatch, $"Mcp-Name is required and must match params.{field}.");
            }
        }

        if (isRequest && metadata?[MetaKeys.ClientCapabilities] is not JsonObject)
        {
            return Error(McpErrorCode.InvalidParams, $"Expected a JSON object at _meta/{MetaKeys.ClientCapabilities}.");
        }

        if (isRequest && method is RequestMethods.Initialize or RequestMethods.Ping or "logging/setLevel"
            or RequestMethods.ResourcesSubscribe or RequestMethods.ResourcesUnsubscribe)
        {
            return Error(McpErrorCode.MethodNotFound, "Method unavailable for this protocol version.");
        }

        return null;
    }

    internal static HttpStatusCode StatusFor(McpErrorCode code) => code switch
    {
        McpErrorCode.MethodNotFound => HttpStatusCode.NotFound,
        McpErrorCode.MissingRequiredClientCapability or McpErrorCode.UnsupportedProtocolVersion or McpErrorCode.HeaderMismatch
            => HttpStatusCode.BadRequest,
        _ => HttpStatusCode.OK,
    };

    private static JsonRpcErrorDetail Error(McpErrorCode code, string message) => new() { Code = (int)code, Message = message };

    private static string? Text(JsonNode? node, string key) =>
        node is JsonObject obj && obj[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
