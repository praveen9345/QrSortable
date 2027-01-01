using System;
using System.Collections.Generic;
using System.Text.Json;
using QrSortable.Components.CoreFeatures.Cloud.AccessManagement.Proxy;

// Legacy (old app / Admin SDK) Firestore document shapes must convert
// without crash or whole-document loss.
public class LegacyOrder
{
    public string MultiuserId { get; set; }
    public string CollectionName => "Orders";
    public string OrderId { get; set; }
    public string TotalPrice { get; set; }      // legacy: numeric in Firestore
    public string ProductQuantity { get; set; } // legacy: integer
    public string DateTime { get; set; }        // legacy: timestamp
    public List<byte[]> PdfFiles { get; set; } = new List<byte[]>();
    public string StatusOfOrder { get; set; }
}
public class LegacyEntry
{
    public string MultiuserId { get; set; }
    public string CollectionName => "StorageEntries";
    public string StorageId { get; set; }
    public string ItemName { get; set; }
    public IList<string> ImageUrls { get; set; } = new List<string>(); // legacy base64 strings
}

class Program
{
    static void Check(bool ok, string name)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) Environment.Exit(1);
    }
    static DocumentSnapshot Doc(string json) =>
        FirestoreRest.ParseDocument(new FirestoreDb("qrsortable-20c2d"), "Orders",
            JsonDocument.Parse(json).RootElement);

    static int Main()
    {
        var order = Doc(@"{""name"":""projects/p/databases/(default)/documents/Orders/doc1"",""fields"":{
            ""MultiuserId"":{""stringValue"":""QS-1234-56789""},
            ""OrderId"":{""stringValue"":""QS-1""},
            ""TotalPrice"":{""doubleValue"":24.99},
            ""ProductQuantity"":{""integerValue"":""2""},
            ""DateTime"":{""timestampValue"":""2026-01-02T03:04:05Z""},
            ""PdfFiles"":{""arrayValue"":{""values"":[{""bytesValue"":""aGVsbG8=""}]}},
            ""StatusOfOrder"":{""stringValue"":""Download""}}}").ConvertTo<LegacyOrder>();
        Check(order.MultiuserId == "QS-1234-56789", "legacy MultiuserId preserved");
        Check(order.TotalPrice.Contains("24.99"), "numeric TotalPrice -> string");
        Check(order.ProductQuantity == "2", "integer quantity -> string");
        Check(order.DateTime.Contains("2026-01-02"), "timestamp -> string");
        Check(order.PdfFiles.Count == 1 && order.PdfFiles[0].Length == 5, "PDF bytes preserved");

        var entry = Doc(@"{""name"":""x/StorageEntries/doc2"",""fields"":{
            ""StorageId"":{""stringValue"":""11111111-1111-1111-1111-111111111111""},
            ""ItemName"":{""stringValue"":""Kitchen box""},
            ""ImageUrls"":{""arrayValue"":{""values"":[{""stringValue"":""aGVsbG8=""}]}}}}").ConvertTo<LegacyEntry>();
        Check(entry.ItemName == "Kitchen box" && entry.ImageUrls.Count == 1, "legacy entry + base64 image list");
        Check(entry.MultiuserId == "doc2", "missing MultiuserId falls back to doc id, no crash");

        var bad = Doc(@"{""name"":""x/Orders/doc3"",""fields"":{
            ""OrderId"":{""stringValue"":""QS-bad""},
            ""TotalPrice"":{""doubleValue"":""NaN""},
            ""ProductQuantity"":{""integerValue"":""not-a-number""},
            ""PdfFiles"":{""arrayValue"":{""values"":[{""bytesValue"":""!!!not-base64!!!""}]}}}}").ConvertTo<LegacyOrder>();
        Check(bad.OrderId == "QS-bad", "malformed fields do not lose whole document");

        var empty = Doc(@"{""name"":""x/Orders/doc4"",""fields"":{}}").ConvertTo<LegacyOrder>();
        Check(empty != null && empty.PdfFiles.Count == 0, "empty legacy doc converts");

        // Encode round-trip of new writes stays legacy-readable types
        var enc = FirestoreRest.EncodeFields(new Dictionary<string, object>
        {
            ["MultiuserId"] = "QS-1234-56789", ["IsSubscribed"] = true,
            ["ImageUrls"] = new List<byte[]> { new byte[] { 1, 2 } },
            ["PdfFiles"] = new List<byte[]>(), ["Name"] = null
        });
        Check(enc.ContainsKey("MultiuserId") && enc.ContainsKey("ImageUrls"), "encode legacy field names");
        Console.WriteLine("ALL PASS");
        return 0;
    }
}
