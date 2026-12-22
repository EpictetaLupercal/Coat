// Coat — Epicteta Lupercal
using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Coat;

// Keep a single immutable copy of the encoded image across undo states. Position,
// opacity and other editable metadata still belong to each individual snapshot.
internal readonly record struct PlanSnapshot(string Json, string? ImageData, ImmutableDictionary<string,string>? Materials)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                type =>
                {
                    if (type.Type == typeof(Plan))
                        type.Properties.Single(property=>property.Name==nameof(Plan.MaterialImages)).ShouldSerialize=(_,_)=>false;
                    if (type.Type == typeof(ReferenceImage))
                        type.Properties.Single(property => property.Name == nameof(ReferenceImage.Data)).ShouldSerialize = (_, _) => false;
                }
            }
        }
    };

    internal static PlanSnapshot Capture(Plan plan) =>
        new(JsonSerializer.Serialize(plan, Options), plan.Background?.Data, plan.MaterialImages.IsEmpty ? null : plan.MaterialImages);

    internal Plan Restore()
    {
        var plan = JsonSerializer.Deserialize<Plan>(Json, Options)!;
        if (Materials != null) plan.MaterialImages=Materials;
        if (plan.Background != null) plan.Background.Data = ImageData!;
        return Plan.Validate(plan);
    }
}
