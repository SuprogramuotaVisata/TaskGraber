using System.Collections;
using System.Reflection;

namespace TaskGraber.Infrastructure.Persistence;

/// <summary>
/// Senesnės DB versijos (LiteDB numatytasis <c>EmptyStringToNull = true</c>) tuščias eilutes išsaugojo kaip null.
/// Domenas tokių laukų nežymi kaip <c>string?</c>, todėl kodas, pvz. <c>t.ProblemOrGoalDescription.Length</c>,
/// lūždavo. Šis pagalbininkas rekursyviai pakeičia null → "" visose ne-nullable <c>string</c> savybėse.
/// </summary>
internal static class NullStringSanitizer
{
    /// <returns><c>true</c>, jei bent viena reikšmė buvo pataisyta.</returns>
    public static bool Sanitize(object? obj)
    {
        var ctx = new NullabilityInfoContext();
        return SanitizeCore(obj, ctx, new HashSet<object>(ReferenceEqualityComparer.Instance));
    }

    private static bool SanitizeCore(object? obj, NullabilityInfoContext ctx, HashSet<object> visited)
    {
        if (obj is null || obj is string || obj.GetType().IsValueType || !visited.Add(obj))
        {
            return false;
        }

        if (obj is IEnumerable sequence)
        {
            bool any = false;
            foreach (var item in sequence)
            {
                any |= SanitizeCore(item, ctx, visited);
            }
            return any;
        }

        bool changed = false;
        foreach (var prop in obj.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (!prop.CanRead || prop.GetIndexParameters().Length > 0) continue;

            if (prop.PropertyType == typeof(string))
            {
                if (!prop.CanWrite || prop.SetMethod?.IsPublic != true) continue;
                if (ctx.Create(prop).WriteState != NullabilityState.NotNull) continue; // string? lieka null
                if (prop.GetValue(obj) is null)
                {
                    prop.SetValue(obj, string.Empty);
                    changed = true;
                }
            }
            else if (!prop.PropertyType.IsValueType && prop.PropertyType != typeof(byte[]) &&
                     prop.PropertyType.Namespace?.StartsWith("System.Reflection", StringComparison.Ordinal) != true)
            {
                changed |= SanitizeCore(prop.GetValue(obj), ctx, visited);
            }
        }
        return changed;
    }
}
