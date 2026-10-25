using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Pet.Common.Perception;

namespace Pet.Reasoning;

/// <summary>The screen model as the model reads it, plus how much was left out.</summary>
/// <param name="Json">Compact JSON (UTF-8 size at most the budget, unless the skeleton alone is larger).</param>
/// <param name="OmittedElements">Elements left out to stay inside the budget.</param>
public sealed record PackedScreen(string Json, int OmittedElements);

/// <summary>
/// Packs a <see cref="ScreenModel"/> for a prompt (plan section 6.2): the foreground window first, then the other
/// windows by z-order; elements in tree order within a byte budget, which the foreground cannot monopolise. A window whose list was cut
/// carries <c>"omitted": n</c>. Handles, process ids, classes and timings are left out; the model does not need them.
/// </summary>
public static class ScreenPacker
{
    /// <summary>Share of the element budget the foreground window may take before other windows get theirs.</summary>
    private const double ForegroundShare = 0.6;

    /// <summary>Elements every other window keeps (budget permitting) before the foreground gets the rest.</summary>
    private const int LeadingElements = 25;

    private static readonly JsonSerializerOptions ElementOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Packs <paramref name="model"/> into at most <paramref name="budgetBytes"/> UTF-8 bytes.</summary>
    public static PackedScreen Pack(ScreenModel model, int budgetBytes)
    {
        var windows = model.Windows.OrderByDescending(w => w.IsForeground).ThenBy(w => w.Z).ToList();
        var elements = windows.Select(w => w.Elements.Select(e => JsonSerializer.Serialize(e, ElementOptions)).ToList()).ToList();

        // Start from the skeleton (every window, no elements), then spend the remaining budget in three passes so a busy
        // foreground window cannot starve the taskbar or a menu: the foreground up to a share of the budget, then the
        // leading elements of every other window, then whatever is left in priority order. Each window keeps a prefix
        // of its elements (tree order).
        var kept = windows.Select(_ => 0).ToArray();
        var used = Encoding.UTF8.GetByteCount(Write(model, windows, elements, kept));
        var foregroundShare = used + (int)((budgetBytes - used) * ForegroundShare);
        for (var w = 0; w < windows.Count; w++)
        {
            var isForeground = windows[w].IsForeground;
            Take(w, isForeground ? int.MaxValue : 0, isForeground ? foregroundShare : 0);
        }

        for (var w = 0; w < windows.Count; w++)
        {
            Take(w, LeadingElements, budgetBytes);
        }

        for (var w = 0; w < windows.Count; w++)
        {
            Take(w, int.MaxValue, budgetBytes);
        }

        var omitted = elements.Select((list, w) => list.Count - kept[w]).Sum();
        return new PackedScreen(Write(model, windows, elements, kept), omitted);

        void Take(int w, int upTo, int limit)
        {
            var list = elements[w];
            while (kept[w] < Math.Min(upTo, list.Count))
            {
                var cost = Encoding.UTF8.GetByteCount(list[kept[w]]) + 1;
                if (used + cost > limit)
                {
                    return;
                }

                used += cost;
                kept[w]++;
            }
        }
    }

    private static string Write(ScreenModel model, List<WindowInfo> windows, List<List<string>> elements, int[] kept)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WritePropertyName("monitor");
            JsonSerializer.Serialize(writer, model.Monitor, ElementOptions);
            writer.WritePropertyName("area");
            JsonSerializer.Serialize(writer, model.Area, ElementOptions);
            if (model.Foreground is { } foreground)
            {
                writer.WriteString("foreground", foreground.Title);
            }

            if (model.TaskbarHidden)
            {
                // Auto-hide: Start and the taskbar buttons are off screen (the prompt says how to reach them).
                writer.WriteString("taskbar", "hidden");
            }

            writer.WriteStartArray("windows");
            for (var w = 0; w < windows.Count; w++)
            {
                var info = windows[w];
                writer.WriteStartObject();
                writer.WriteString("id", info.Id);
                writer.WriteString("title", info.Title);
                writer.WriteString("process", info.Process);
                writer.WritePropertyName("rect");
                JsonSerializer.Serialize(writer, info.Rect, ElementOptions);
                writer.WriteNumber("z", info.Z);
                if (info.IsForeground)
                {
                    writer.WriteBoolean("foreground", true);
                }

                if (info.UiaUnavailable)
                {
                    // "elevated" when known (pixels only: the prompt asks for point targets there), otherwise true.
                    if (info.UiaUnavailableReason is { } reason)
                    {
                        writer.WriteString("uiaUnavailable", reason);
                    }
                    else
                    {
                        writer.WriteBoolean("uiaUnavailable", true);
                    }
                }

                writer.WriteStartArray("elements");
                foreach (var json in elements[w].Take(kept[w]))
                {
                    writer.WriteRawValue(json, skipInputValidation: true);
                }

                writer.WriteEndArray();
                var omitted = elements[w].Count - kept[w];
                if (omitted > 0)
                {
                    writer.WriteNumber("omitted", omitted);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
