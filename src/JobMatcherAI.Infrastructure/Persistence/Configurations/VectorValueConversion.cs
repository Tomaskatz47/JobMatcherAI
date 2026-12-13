using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Pgvector;

namespace JobMatcherAI.Infrastructure.Persistence.Configurations;

internal static class VectorValueConversion
{
    public static readonly ValueConverter<float[]?, Vector?> FloatArrayToVectorConverter = new(
        v => v == null ? null : new Vector(v),
        v => v == null ? null : v.ToArray());

    public static readonly ValueComparer<float[]?> FloatArrayComparer = new(
        (a, b) => a != null && b != null ? a.SequenceEqual(b) : a == b,
        v => v == null ? 0 : v.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
        v => v == null ? null : v.ToArray());
}
