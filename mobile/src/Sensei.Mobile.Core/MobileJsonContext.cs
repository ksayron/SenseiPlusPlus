using System.Text.Json.Serialization;
using Sensei.Mobile.Core.Contracts;

namespace Sensei.Mobile.Core;

// Explicit metadata keeps transport/recovery serialization safe in trimmed Android builds.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    NumberHandling = JsonNumberHandling.AllowReadingFromString, UseStringEnumConverter = true)]
[JsonSerializable(typeof(object))]
[JsonSerializable(typeof(System.Text.Json.JsonElement))]
[JsonSerializable(typeof(ActivityReceipt))]
[JsonSerializable(typeof(AccountSession))]
[JsonSerializable(typeof(Page<TopicResource>))]
[JsonSerializable(typeof(Page<SessionResource>))]
[JsonSerializable(typeof(SessionResource))]
[JsonSerializable(typeof(MaterialResource))]
[JsonSerializable(typeof(MutationResource))]
[JsonSerializable(typeof(Preview))]
[JsonSerializable(typeof(AssistanceView))]
[JsonSerializable(typeof(ItemPresentation))]
[JsonSerializable(typeof(SessionSetup))]
[JsonSerializable(typeof(StartSessionRequest))]
[JsonSerializable(typeof(OperationRequest))]
[JsonSerializable(typeof(DraftRequest))]
[JsonSerializable(typeof(ItemCommand))]
[JsonSerializable(typeof(MaterialViewRequest))]
[JsonSerializable(typeof(Credentials))]
[JsonSerializable(typeof(LocalDraft))]
[JsonSerializable(typeof(PendingRequest))]
internal partial class MobileJsonContext : JsonSerializerContext;
