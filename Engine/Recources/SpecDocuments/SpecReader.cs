using System.Text.Json;
using Microsoft.Xna.Framework;

namespace Engine.Recources.SpecDocuments
{
    /// <summary>
    /// Reads fields of a spec (.omodel, .omap) and collects every problem with its JSON path, instead of throwing on
    /// the first one. Field names are case-insensitive and any number may be a "=formula" over <see cref="Values"/>.
    /// </summary>
    public sealed class SpecReader
    {
        public static readonly JsonDocumentOptions Options = new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            MaxDepth = 64,
        };

        public readonly List<SpecIssue> Errors = new List<SpecIssue>();
        public readonly List<SpecIssue> Warnings = new List<SpecIssue>();
        public readonly Dictionary<string, double> Values = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>The part or node being read, added to the issues.</summary>
        public string Id;

        public void Error(string path, string message) => Errors.Add(new SpecIssue(path, message, Id));
        public void Warn(string path, string message) => Warnings.Add(new SpecIssue(path, message, Id));

        public static string Join(string path, string name) => string.IsNullOrEmpty(path) ? name : path + "." + name;

        public static bool TryGet(JsonElement obj, string name, out JsonElement value)
        {
            value = default;
            if (obj.ValueKind != JsonValueKind.Object) return false;
            foreach (JsonProperty property in obj.EnumerateObject())
            {
                if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (property.Value.ValueKind == JsonValueKind.Null) return false;
                value = property.Value;
                return true;
            }
            return false;
        }

        public bool Object(JsonElement element, string path)
        {
            if (element.ValueKind == JsonValueKind.Object) return true;
            Error(path, "must be an object { }");
            return false;
        }

        public void CheckFields(JsonElement obj, string path, IReadOnlyCollection<string> known)
        {
            foreach (JsonProperty property in obj.EnumerateObject())
            {
                if (known.Contains(property.Name, StringComparer.OrdinalIgnoreCase)) continue;
                Warn(Join(path, property.Name), "unknown field '" + property.Name + "' is ignored" + DidYouMean(property.Name, known));
            }
        }

        public bool TryNumber(JsonElement value, string path, out double number)
        {
            number = 0;
            if (value.ValueKind == JsonValueKind.Number)
            {
                if (value.TryGetDouble(out number) && double.IsFinite(number)) return true;
                Error(path, "must be a finite number");
                return false;
            }
            if (value.ValueKind == JsonValueKind.String)
            {
                string text = value.GetString();
                if (text != null && text.StartsWith("="))
                {
                    if (SpecFormula.TryEvaluate(text, Values, out number, out string error)) return true;
                    Error(path, "bad formula '" + text + "': " + error);
                    return false;
                }
            }
            Error(path, "must be a number (or a formula starting with =)");
            return false;
        }

        public float Number(JsonElement obj, string name, string path, float fallback,
            float min = float.MinValue, float max = float.MaxValue)
        {
            if (!TryGet(obj, name, out JsonElement value)) return fallback;
            string field = Join(path, name);
            if (!TryNumber(value, field, out double number)) return fallback;
            if (number < min) { Error(field, "must be at least " + Text(min)); return fallback; }
            if (number > max) { Error(field, "must be at most " + Text(max)); return fallback; }
            return (float)number;
        }

        /// <summary>A size in metres: above zero and at most 1000.</summary>
        public float Size(JsonElement obj, string name, string path, float fallback)
        {
            if (!TryGet(obj, name, out JsonElement value)) return fallback;
            string field = Join(path, name);
            if (!TryNumber(value, field, out double number)) return fallback;
            if (number <= 0 || number > 1000)
            {
                Error(field, "must be > 0 and at most 1000 m (is " + Text(number) + ")");
                return fallback;
            }
            return (float)number;
        }

        public int Integer(JsonElement obj, string name, string path, int fallback, int min, int max)
        {
            if (!TryGet(obj, name, out JsonElement value)) return fallback;
            string field = Join(path, name);
            if (!TryNumber(value, field, out double number)) return fallback;
            int rounded = (int)Math.Round(Math.Clamp(number, int.MinValue, int.MaxValue));
            if (Math.Abs(number - rounded) > 1e-6) { Error(field, "must be a whole number"); return fallback; }
            if (rounded < min || rounded > max) { Error(field, "must be from " + min + " to " + max); return fallback; }
            return rounded;
        }

        public bool Flag(JsonElement obj, string name, string path, bool fallback)
        {
            if (!TryGet(obj, name, out JsonElement value)) return fallback;
            if (value.ValueKind == JsonValueKind.True) return true;
            if (value.ValueKind == JsonValueKind.False) return false;
            Error(Join(path, name), "must be true or false");
            return fallback;
        }

        public string Text(JsonElement obj, string name, string path, string fallback)
        {
            if (!TryGet(obj, name, out JsonElement value)) return fallback;
            if (value.ValueKind == JsonValueKind.String) return value.GetString();
            Error(Join(path, name), "must be a text");
            return fallback;
        }

        private bool Components(JsonElement value, string path, int count, float[] into)
        {
            if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != count)
            {
                Error(path, "must be a list of " + count + " numbers");
                return false;
            }
            int i = 0;
            bool ok = true;
            foreach (JsonElement item in value.EnumerateArray())
            {
                if (TryNumber(item, path + "[" + i + "]", out double number))
                {
                    if (Math.Abs(number) > 100000) { Error(path + "[" + i + "]", "is out of range"); ok = false; }
                    else into[i] = (float)number;
                }
                else ok = false;
                i++;
            }
            return ok;
        }

        public bool TryVector2(JsonElement value, string path, out Vector2 vector)
        {
            var parts = new float[2];
            bool ok = Components(value, path, 2, parts);
            vector = new Vector2(parts[0], parts[1]);
            return ok;
        }

        public bool TryVector3(JsonElement value, string path, out Vector3 vector)
        {
            var parts = new float[3];
            bool ok = Components(value, path, 3, parts);
            vector = new Vector3(parts[0], parts[1], parts[2]);
            return ok;
        }

        public Vector3 Vector(JsonElement obj, string name, string path, Vector3 fallback)
        {
            if (!TryGet(obj, name, out JsonElement value)) return fallback;
            return TryVector3(value, Join(path, name), out Vector3 vector) ? vector : fallback;
        }

        public List<Vector2> Points2(JsonElement value, string path, int min, int max)
        {
            var points = new List<Vector2>();
            if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() < min || value.GetArrayLength() > max)
            {
                Error(path, "must be a list of " + min + " to " + max + " points [x, y]");
                return points;
            }
            int i = 0;
            foreach (JsonElement item in value.EnumerateArray())
            {
                if (TryVector2(item, path + "[" + i + "]", out Vector2 point)) points.Add(point);
                i++;
            }
            return points;
        }

        public List<Vector3> Points3(JsonElement value, string path, int min, int max)
        {
            var points = new List<Vector3>();
            if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() < min || value.GetArrayLength() > max)
            {
                Error(path, "must be a list of " + min + " to " + max + " points [x, y, z]");
                return points;
            }
            int i = 0;
            foreach (JsonElement item in value.EnumerateArray())
            {
                if (TryVector3(item, path + "[" + i + "]", out Vector3 point)) points.Add(point);
                i++;
            }
            return points;
        }

        private static string Text(double number) => number.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>" (did you mean 'x'?)" for the closest valid name, or an empty text.</summary>
        public static string DidYouMean(string given, IEnumerable<string> valid)
        {
            string closest = Closest(given, valid);
            return closest == null ? "" : ", did you mean '" + closest + "'?";
        }

        public static string Closest(string given, IEnumerable<string> valid)
        {
            if (string.IsNullOrEmpty(given) || valid == null) return null;
            string best = null;
            int bestDistance = Math.Max(2, given.Length / 2) + 1;
            foreach (string candidate in valid)
            {
                int distance = Distance(given.ToLowerInvariant(), candidate.ToLowerInvariant());
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = candidate;
            }
            return best;
        }

        private static int Distance(string a, string b)
        {
            if (a.Length > 64 || b.Length > 64) return int.MaxValue;
            var row = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) row[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                int diagonal = row[0];
                row[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int above = row[j];
                    row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                    diagonal = above;
                }
            }
            return row[b.Length];
        }
    }
}
