using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MoveStack.Domain.Packing;

public static class Fingerprint
{
    public static string Compute(OptimizationRequest request, string algorithmVersion)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(algorithmVersion);
        ArgumentNullException.ThrowIfNull(request.Space);
        ArgumentNullException.ThrowIfNull(request.ItemTypes);

        var canonical = new StringBuilder(1024);
        Append(canonical, request.Space.WidthMm);
        Append(canonical, request.Space.HeightMm);
        Append(canonical, request.Space.DepthMm);
        Append(canonical, request.Space.DoorWidthMm);
        Append(canonical, request.Space.DoorHeightMm);
        Append(canonical, request.Space.MaxPayloadG);
        foreach (var item in request.ItemTypes.OrderBy(item => item.Id))
        {
            Append(canonical, item.Id.ToString("N", CultureInfo.InvariantCulture));
            Append(canonical, item.Label);
            Append(canonical, item.Color);
            Append(canonical, item.WidthMm);
            Append(canonical, item.HeightMm);
            Append(canonical, item.DepthMm);
            Append(canonical, item.WeightG);
            Append(canonical, item.Quantity);
            Append(canonical, item.MustStayUpright);
            Append(canonical, item.Fragile);
            Append(canonical, item.CanHaveItemsOnTop);
            Append(canonical, item.MaxSupportedLoadG);
            Append(canonical, (int)item.UnloadPriority);
        }

        Append(canonical, algorithmVersion);
        Append(canonical, request.Seed);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString())));
    }

    private static void Append(StringBuilder builder, string? value)
    {
        if (value is null)
        {
            builder.Append("-1:");
            return;
        }

        builder.Append(value.Length.ToString(CultureInfo.InvariantCulture));
        builder.Append(':');
        builder.Append(value);
        builder.Append('|');
    }

    private static void Append(StringBuilder builder, int value) =>
        Append(builder, value.ToString(CultureInfo.InvariantCulture));

    private static void Append(StringBuilder builder, int? value) =>
        Append(builder, value?.ToString(CultureInfo.InvariantCulture));

    private static void Append(StringBuilder builder, bool value) =>
        Append(builder, value ? "1" : "0");
}
