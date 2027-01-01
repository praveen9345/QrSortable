namespace QrSortable.Components.CoreFeatures.Cloud.AccessManagement.Proxy
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Reflection;
    using System.Text;
    using System.Text.Json;
    using System.Threading.Tasks;

    // Minimal Firestore REST client replacing the Google.Cloud.Firestore Admin SDK.
    // No service-account key is shipped in the app. Access is scoped by the
    // caller to a single MultiuserId; unscoped collection reads are refused.
    // NOTE: this relies on the project's current Firestore rules. Locking the
    // rules down requires a server-side proxy / Firebase Auth (console change,
    // intentionally not done here) - see docs/FIREBASE-SECURITY.md.

    [AttributeUsage(AttributeTargets.Class)] public sealed class FirestoreDataAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Property)] public sealed class FirestorePropertyAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Property)] public sealed class FirestoreDocumentIdAttribute : Attribute { }

    public enum SetOptions { Overwrite }

    public sealed class Blob
    {
        public byte[] Bytes { get; }
        public Blob(byte[] bytes) => Bytes = bytes;
        public byte[] ToByteArray() => Bytes;
    }

    internal static class FirestoreRest
    {
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

        public static string Base(string projectId) =>
            $"https://firestore.googleapis.com/v1/projects/{projectId}/databases/(default)/documents";

        public static async Task<JsonDocument> SendAsync(HttpMethod method, string url, object body = null)
        {
            using var req = new HttpRequestMessage(method, url);
            if (body != null)
                req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var resp = await Http.SendAsync(req);
            var text = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                throw new HttpRequestException($"Firestore REST {(int)resp.StatusCode}: {Truncate(text)}");
            return string.IsNullOrWhiteSpace(text) ? JsonDocument.Parse("{}") : JsonDocument.Parse(text);
        }

        private static string Truncate(string s) => s.Length <= 300 ? s : s.Substring(0, 300);

        public static object EncodeValue(object value)
        {
            switch (value)
            {
                case null: return new Dictionary<string, object> { ["nullValue"] = null };
                case string s: return new Dictionary<string, object> { ["stringValue"] = s };
                case bool b: return new Dictionary<string, object> { ["booleanValue"] = b };
                case int i: return new Dictionary<string, object> { ["integerValue"] = i.ToString() };
                case long l: return new Dictionary<string, object> { ["integerValue"] = l.ToString() };
                case double d: return new Dictionary<string, object> { ["doubleValue"] = d };
                case float f: return new Dictionary<string, object> { ["doubleValue"] = (double)f };
                case decimal m: return new Dictionary<string, object> { ["doubleValue"] = (double)m };
                case byte[] bytes: return new Dictionary<string, object> { ["bytesValue"] = Convert.ToBase64String(bytes) };
                case Blob blob: return new Dictionary<string, object> { ["bytesValue"] = Convert.ToBase64String(blob.Bytes) };
                case DateTime dt: return new Dictionary<string, object> { ["stringValue"] = dt.ToString("o", System.Globalization.CultureInfo.InvariantCulture) };
                case IEnumerable seq:
                    return new Dictionary<string, object>
                    {
                        ["arrayValue"] = new Dictionary<string, object>
                        {
                            ["values"] = seq.Cast<object>().Select(EncodeValue).ToList()
                        }
                    };
                default: return new Dictionary<string, object> { ["stringValue"] = value.ToString() ?? string.Empty };
            }
        }

        public static Dictionary<string, object> EncodeFields(IDictionary<string, object> document) =>
            document.ToDictionary(kv => kv.Key, kv => EncodeValue(kv.Value));

        public static object DecodeValue(JsonElement v)
        {
            if (v.TryGetProperty("stringValue", out var s)) return s.GetString() ?? string.Empty;
            if (v.TryGetProperty("booleanValue", out var b)) return b.GetBoolean();
            // Legacy/malformed values decode to null, never crash sync.
            if (v.TryGetProperty("integerValue", out var i))
                return long.TryParse(i.GetString(), out var lv) ? lv : null;
            if (v.TryGetProperty("doubleValue", out var d))
                return d.ValueKind == JsonValueKind.Number ? d.GetDouble()
                    : double.TryParse(d.GetString(), System.Globalization.NumberStyles.Any,
                        System.Globalization.CultureInfo.InvariantCulture, out var dv) ? dv : null;
            if (v.TryGetProperty("bytesValue", out var by))
            {
                try { return Convert.FromBase64String(by.GetString() ?? string.Empty); }
                catch { return null; }
            }
            if (v.TryGetProperty("timestampValue", out var t)) return t.GetString() ?? string.Empty;
            if (v.TryGetProperty("arrayValue", out var a))
            {
                var list = new List<object>();
                if (a.TryGetProperty("values", out var values))
                    foreach (var item in values.EnumerateArray()) list.Add(DecodeValue(item));
                return list;
            }
            if (v.TryGetProperty("mapValue", out var m))
            {
                var map = new Dictionary<string, object>();
                if (m.TryGetProperty("fields", out var fields))
                    foreach (var f in fields.EnumerateObject()) map[f.Name] = DecodeValue(f.Value);
                return map;
            }
            return null;
        }

        public static DocumentSnapshot ParseDocument(FirestoreDb db, string collection, JsonElement doc)
        {
            var name = doc.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
            var id = name.Split('/').LastOrDefault() ?? string.Empty;
            var fields = new Dictionary<string, object>();
            if (doc.TryGetProperty("fields", out var f))
                foreach (var field in f.EnumerateObject()) fields[field.Name] = DecodeValue(field.Value);
            return new DocumentSnapshot(db, collection, id, fields, exists: true);
        }
    }

    public sealed class FirestoreDb
    {
        internal string ProjectId { get; }
        public FirestoreDb(string projectId) => ProjectId = projectId;
        public CollectionReference Collection(string name) => new CollectionReference(this, name);
        public WriteBatch StartBatch() => new WriteBatch(this);
    }

    public sealed class CollectionReference
    {
        private readonly FirestoreDb _db;
        internal string Name { get; }
        internal CollectionReference(FirestoreDb db, string name) { _db = db; Name = name; }

        public Query WhereEqualTo(string field, object value) =>
            new Query(_db, Name).WhereEqualTo(field, value);

        public DocumentReference Document(string id) => new DocumentReference(_db, Name, id);

        public async Task<DocumentReference> AddAsync(IDictionary<string, object> document)
        {
            using var doc = await FirestoreRest.SendAsync(HttpMethod.Post,
                $"{FirestoreRest.Base(_db.ProjectId)}/{Uri.EscapeDataString(Name)}",
                new Dictionary<string, object> { ["fields"] = FirestoreRest.EncodeFields(document) });
            var snap = FirestoreRest.ParseDocument(_db, Name, doc.RootElement);
            return Document(snap.Id);
        }

        public Task<QuerySnapshot> GetSnapshotAsync() =>
            throw new InvalidOperationException(
                "Unscoped collection reads are refused; query by MultiuserId instead.");
    }

    public sealed class Query
    {
        private readonly FirestoreDb _db;
        private readonly string _collection;
        private readonly List<(string Field, object Value)> _filters = new();
        private int? _limit;

        internal Query(FirestoreDb db, string collection) { _db = db; _collection = collection; }

        public Query WhereEqualTo(string field, object value) { _filters.Add((field, value)); return this; }
        public Query Limit(int limit) { _limit = limit; return this; }

        public async Task<QuerySnapshot> GetSnapshotAsync()
        {
            // Identity-scoped queries only: MultiuserId normally, plus
            // CustomerId/Email so a legacy blank-MultiuserId subscription
            // orphan can be found and repaired. Unscoped reads refused.
            if (!_filters.Any(f => f.Field == "MultiuserId" ||
                                   f.Field == "CustomerId" ||
                                   f.Field == "Email"))
                throw new InvalidOperationException(
                    "Firestore queries must be scoped by MultiuserId, CustomerId or Email.");

            var filterObjects = _filters.Select(f => (object)new Dictionary<string, object>
            {
                ["fieldFilter"] = new Dictionary<string, object>
                {
                    ["field"] = new Dictionary<string, object> { ["fieldPath"] = f.Field },
                    ["op"] = "EQUAL",
                    ["value"] = FirestoreRest.EncodeValue(f.Value)
                }
            }).ToList();

            var structured = new Dictionary<string, object>
            {
                ["from"] = new[] { new Dictionary<string, object> { ["collectionId"] = _collection } },
                ["where"] = filterObjects.Count == 1
                    ? filterObjects[0]
                    : new Dictionary<string, object>
                    {
                        ["compositeFilter"] = new Dictionary<string, object>
                        {
                            ["op"] = "AND",
                            ["filters"] = filterObjects
                        }
                    }
            };
            // Paginate so large legacy accounts do not hang/time out on
            // one huge response. Order by document name for stable pages.
            structured["orderBy"] = new[]
            {
                new Dictionary<string, object>
                {
                    ["field"] = new Dictionary<string, object> { ["fieldPath"] = "__name__" },
                    ["direction"] = "ASCENDING"
                }
            };
            var docs = new List<DocumentSnapshot>();
            int pageSize = _limit ?? 50;
            int offset = 0;
            while (true)
            {
                structured["limit"] = pageSize;
                structured["offset"] = offset;
                using var doc = await FirestoreRest.SendAsync(HttpMethod.Post,
                    $"{FirestoreRest.Base(_db.ProjectId)}:runQuery",
                    new Dictionary<string, object> { ["structuredQuery"] = structured });
                int pageCount = 0;
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    foreach (var row in doc.RootElement.EnumerateArray())
                        if (row.TryGetProperty("document", out var d))
                        {
                            docs.Add(FirestoreRest.ParseDocument(_db, _collection, d));
                            pageCount++;
                        }
                if (_limit.HasValue || pageCount < pageSize) break;
                offset += pageCount;
            }
            return new QuerySnapshot(docs);
        }
    }

    public sealed class QuerySnapshot
    {
        public IReadOnlyList<DocumentSnapshot> Documents { get; }
        public int Count => Documents.Count;
        internal QuerySnapshot(List<DocumentSnapshot> docs) => Documents = docs;
    }

    public sealed class DocumentReference
    {
        private readonly FirestoreDb _db;
        internal string CollectionName { get; }
        public string Id { get; }
        internal DocumentReference(FirestoreDb db, string collection, string id)
        { _db = db; CollectionName = collection; Id = id; }

        private string Url =>
            $"{FirestoreRest.Base(_db.ProjectId)}/{Uri.EscapeDataString(CollectionName)}/{Uri.EscapeDataString(Id)}";

        public async Task<DocumentSnapshot> GetSnapshotAsync()
        {
            try
            {
                using var doc = await FirestoreRest.SendAsync(HttpMethod.Get, Url);
                return FirestoreRest.ParseDocument(_db, CollectionName, doc.RootElement);
            }
            catch (HttpRequestException ex) when (ex.Message.Contains("404"))
            {
                return new DocumentSnapshot(_db, CollectionName, Id,
                    new Dictionary<string, object>(), exists: false);
            }
        }

        public async Task SetAsync(IDictionary<string, object> document, SetOptions options)
        {
            using var _ = await FirestoreRest.SendAsync(new HttpMethod("PATCH"), Url,
                new Dictionary<string, object> { ["fields"] = FirestoreRest.EncodeFields(document) });
        }

        public async Task DeleteAsync()
        {
            using var _ = await FirestoreRest.SendAsync(HttpMethod.Delete, Url);
        }
    }

    public sealed class DocumentSnapshot
    {
        private readonly FirestoreDb _db;
        private readonly string _collection;
        private readonly Dictionary<string, object> _fields;
        public string Id { get; }
        public bool Exists { get; }
        public DocumentReference Reference => new DocumentReference(_db, _collection, Id);

        internal DocumentSnapshot(FirestoreDb db, string collection, string id,
            Dictionary<string, object> fields, bool exists)
        { _db = db; _collection = collection; Id = id; _fields = fields; Exists = exists; }

        public bool ContainsField(string field) => _fields.ContainsKey(field);

        public T GetValue<T>(string field)
        {
            // Upgrade safety: a legacy/malformed field must never crash sync.
            try
            {
                if (!_fields.TryGetValue(field, out var value) || value == null) return default;
                if (value is T typed) return typed;
                if (typeof(T) == typeof(string)) return (T)(object)value.ToString();
                if (typeof(T) == typeof(bool) && value is string bs &&
                    bool.TryParse(bs, out var parsed)) return (T)(object)parsed;
                return (T)Convert.ChangeType(value, typeof(T),
                    System.Globalization.CultureInfo.InvariantCulture);
            }
            catch { return default; }
        }

        public T ConvertTo<T>()
        {
            var obj = (T)Activator.CreateInstance(typeof(T));
            foreach (var prop in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!prop.CanWrite) continue;
                if (prop.Name == "CollectionName") continue;
                if (!_fields.TryGetValue(prop.Name, out var value) || value == null)
                {
                    if (prop.Name == "MultiuserId") prop.SetValue(obj, Id);
                    continue;
                }
                // One legacy/malformed field must not lose the whole document.
                try { prop.SetValue(obj, ConvertForProperty(value, prop.PropertyType)); }
                catch { /* keep default for this field, preserve the rest */ }
            }
            return obj;
        }

        private static object ConvertForProperty(object value, Type target)
        {
            if (target.IsInstanceOfType(value)) return value;
            if (target == typeof(string)) return value.ToString();
            if (value is List<object> list)
            {
                if (target == typeof(List<byte[]>))
                    return list.Select(x => x is byte[] b ? b
                        : Convert.FromBase64String(x.ToString())).ToList();
                if (typeof(IList<string>).IsAssignableFrom(target) || target == typeof(List<string>))
                    return list.Select(x => x is byte[] b ? Convert.ToBase64String(b)
                        : x?.ToString() ?? string.Empty).ToList();
            }
            if (target == typeof(Guid)) return Guid.Parse(value.ToString());
            if (target == typeof(DateTime)) return DateTime.Parse(value.ToString(),
                System.Globalization.CultureInfo.InvariantCulture);
            return Convert.ChangeType(value, target,
                System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    public sealed class WriteBatch
    {
        private readonly FirestoreDb _db;
        private readonly List<DocumentReference> _deletes = new();
        internal WriteBatch(FirestoreDb db) => _db = db;
        public void Delete(DocumentReference reference) => _deletes.Add(reference);

        public async Task CommitAsync()
        {
            if (_deletes.Count == 0) return;
            var writes = _deletes.Select(r => (object)new Dictionary<string, object>
            {
                ["delete"] = $"projects/{_db.ProjectId}/databases/(default)/documents/{r.CollectionName}/{r.Id}"
            }).ToList();
            using var _ = await FirestoreRest.SendAsync(HttpMethod.Post,
                $"{FirestoreRest.Base(_db.ProjectId)}:commit",
                new Dictionary<string, object> { ["writes"] = writes });
            _deletes.Clear();
        }
    }
}
