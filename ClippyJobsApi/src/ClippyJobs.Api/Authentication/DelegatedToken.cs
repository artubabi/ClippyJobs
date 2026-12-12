using System.Security.Claims;
using System.Text.Json;

namespace ClippyJobs.Api.Authentication;

/// <summary>A token with an <c>act</c> claim (RFC 8693) was issued by token exchange: a client acts for the recruiter (ADR-019).</summary>
public static class DelegatedToken
{
    public const string ActorClaimType = "act";
    public const string DelegatedByLogProperty = "DelegatedBy";

    private const int MaxActorLength = 64;
    private const string UnknownActor = "unknown";

    public static bool IsDelegated(ClaimsPrincipal user) => user.HasClaim(claim => claim.Type == ActorClaimType);

    /// <summary>The client named in <c>act.sub</c>, shortened for the log, or <c>unknown</c> when the claim has another shape. Null for a direct token.</summary>
    public static string? ActorOf(ClaimsPrincipal user)
    {
        var claim = user.FindFirst(ActorClaimType);
        return claim is null ? null : ReadSubject(claim.Value);
    }

    private static string Shorten(string actor) =>
        actor.Length <= MaxActorLength ? actor : actor[..(char.IsHighSurrogate(actor[MaxActorLength - 1]) ? MaxActorLength - 1 : MaxActorLength)];

    private static string ReadSubject(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement is { ValueKind: JsonValueKind.Object } root
                && root.TryGetProperty("sub", out var sub)
                && sub.ValueKind == JsonValueKind.String
                && sub.GetString() is { Length: > 0 } actor
                    ? Shorten(actor)
                    : UnknownActor;
        }
        catch (JsonException)
        {
            return UnknownActor;
        }
    }
}
