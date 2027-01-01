namespace QrSortable.Components.CoreFeatures.Cloud.BackendCommunication
{
    using QrSortable.Components.CoreFeatures.Cloud.AccessManagement.Proxy;
    using QrSortable.Components.CoreFeatures.Cloud.AccessManagement;
    using QrSortable.Components.CoreFeatures.DataManagement.General;
    using QrSortable.Components.CoreFeatures.DataManagement.General.Models;
    using QrSortable.Components.CoreFeatures.OrdersPayments;
    using QrSortable.Components.PlatformUtils;
    using QrSortable.Components.UiFunctionality.Notification;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;

    /// <summary>
    ///     Implementation of a backend synchronization to upload data from the general database.
    /// </summary>
    public class GeneralDatabaseSynchronizationManager : IGeneralDatabaseSynchronizationManager
    {
        private readonly IDatabaseManager _databaseManager;
        private readonly IGeneralInformationManager _generalInfoManager;
        private readonly IToastService _toast;
        private readonly IConnectivityService _connectivityService;
        private readonly ISharedMethodService _sharedMethodService;
        private readonly ISubscriptionService _subscriptionService;

        public GeneralDatabaseSynchronizationManager(IDatabaseManager databaseManager, IGeneralInformationManager generalInfoManager,
            IToastService toast, IConnectivityService connectivityService,
            ISharedMethodService sharedMethodService, ISubscriptionService subscriptionService)
        {
            _databaseManager = databaseManager;
            _generalInfoManager = generalInfoManager;
            _toast = toast;
            _connectivityService = connectivityService;

            _sharedMethodService = sharedMethodService;
            _subscriptionService = subscriptionService;
        }

        /// <summary>
        ///     Transfers all relevant data that was collected within the app to the backend.
        /// </summary>
        /// <returns>
        ///     True, if the last backup synchronization was updated successfully or if backend is not used. False, otherwise.
        /// </returns>
        public async Task<bool> SynchronizeAppDataAsync()
        {
            // Upgrade safety: sync must never crash/hang the app or lose
            // local data, whatever legacy backend data looks like.
            try { return await SynchronizeAppDataCoreAsync(); }
            catch (Exception ex)
            {
                Console.WriteLine($"SynchronizeAppDataAsync failed, local data kept: {ex}");
                return false;
            }
        }

        private async Task<bool> SynchronizeAppDataCoreAsync()
        {
            // Check internet connection
            var isInternetConnectionAvailable = await _connectivityService.CheckInternetConnectionAvailableAsync();
            if (!isInternetConnectionAvailable)
                return false;

            // Get general information
            if (!(await _generalInfoManager.GetGeneralInformationAsync()).IsBackendUsed)
                return false;

            // Get local storage entries
            var dbStorage = await _databaseManager.GetListAsync<StorageEntry>() ?? new List<StorageEntry>();

            // Get backend Firestore entries
            var db = await FirestoreDbFactory.CreateAsync(FirebaseConfig.PROJECT_ID);
            var collection = db.Collection("StorageEntries");

            var multiuserId = (await _generalInfoManager.GetGeneralInformationAsync()).MultiUserId;
            if (string.IsNullOrWhiteSpace(multiuserId)) return false;

            var querySnapshot = await collection
                .WhereEqualTo("MultiuserId", multiuserId)
                .GetSnapshotAsync();

            // Early return if both local and backend are empty
            if ((dbStorage == null || !dbStorage.Any()) && querySnapshot.Count == 0)
                return false;

            // Convert backend to dictionary
            // Duplicate-safe: legacy duplicates must not crash sync.
            var backendEntries = querySnapshot.Documents
                .Where(d => d.ContainsField("StorageId")
                    && !string.IsNullOrWhiteSpace(d.GetValue<string>("StorageId")))
                .GroupBy(d => d.GetValue<string>("StorageId"))
                .ToDictionary(g => g.Key, g => g.First());

            var localEntries = dbStorage
                .GroupBy(e => _sharedMethodService.ConvertToString(e.StorageId))
                .ToDictionary(g => g.Key, g => g.First());

            // Early return if data is identical
            if (backendEntries.Count == localEntries.Count)
            {
                bool allSame = true;

                foreach (var backendKvp in backendEntries)
                {
                    var storageId = backendKvp.Key;
                    var backendDoc = backendKvp.Value;

                    if (!localEntries.TryGetValue(storageId, out var localEntry))
                    {
                        allSame = false;
                        break;
                    }

                    // Download backend images
                    var backendImages = ReadImagesFromFirestore(backendDoc);

                    var backendCategory = backendDoc.GetValue<string>("Category");
                    var backendBarcodeValue = backendDoc.GetValue<string>("BarcodeValue");
                    var backendBarcodeType = backendDoc.GetValue<string>("BarcodeType");
                    var backendLocation = backendDoc.GetValue<string>("Location");
                    var backendSearchInfo = backendDoc.GetValue<string>("SearchInfo");
                    var backendItemName = backendDoc.GetValue<string>("ItemName");
                    var backendDescription = backendDoc.GetValue<string>("Description");
                    var backendBackgroundColorHex = backendDoc.GetValue<string>("BackgroundColorHex");
                    var compareImageLists = CompareImageLists(localEntry.ImageList, backendImages);

                    // Compare all fields including images
                    if (localEntry.Category != backendCategory || localEntry.BarcodeValue != backendBarcodeValue ||
                       localEntry.BarcodeType != backendBarcodeType || localEntry.Location != backendLocation ||
                       localEntry.SearchInfo != backendSearchInfo || localEntry.ItemName != backendItemName ||
                       localEntry.Description != backendDescription || !compareImageLists)
                    {
                        allSame = false;
                        break;
                    }
                }
                if (allSame)
                {
                    return true; // All data matches → skip sync
                }
            }

            // No backend → upload all
            if (querySnapshot.Count == 0)
            {
                foreach (var entry in dbStorage)
                {
                    dynamic dataDec = entry;
                    var document = new Dictionary<string, object>
                     {
                        { "MultiuserId",  multiuserId ?? string.Empty },
                        { "StorageId", _sharedMethodService.ConvertToString(dataDec.StorageId) ?? string.Empty },
                        { "Category", dataDec.Category ?? string.Empty },
                        { "CreatedDate", _sharedMethodService.ConvertToString(dataDec.CreatedDate) ?? string.Empty },
                        { "BarcodeValue", dataDec.BarcodeValue ?? string.Empty },
                        { "BarcodeType", dataDec.BarcodeType ?? string.Empty },
                        { "Location", dataDec.Location ?? string.Empty },
                        { "SearchInfo", dataDec.SearchInfo ?? string.Empty },
                        { "ItemName", dataDec.ItemName ?? string.Empty },
                        { "Description", dataDec.Description ?? string.Empty },
                        { "ImageUrls",  dataDec.ImageList ??  new List<string>()},
                        { "BackgroundColorHex", dataDec.BackgroundColorHex ?? string.Empty }
                    };

                    await collection.AddAsync(document);

                }
                return true;
            }

            // Backend exists → sync new & existing
            foreach (var entry in dbStorage)
            {
                var storageId = _sharedMethodService.ConvertToString(entry.StorageId) ?? string.Empty;

                backendEntries.TryGetValue(storageId, out var backendDoc);

                dynamic dataDec = entry;

                // Upload new images
                var document = new Dictionary<string, object>
                {
                    { "MultiuserId",  multiuserId ?? string.Empty },
                    { "StorageId", storageId },
                    { "Category", dataDec.Category ?? string.Empty },
                    { "CreatedDate", _sharedMethodService.ConvertToString(dataDec.CreatedDate) ?? string.Empty },
                    { "BarcodeValue", dataDec.BarcodeValue ?? string.Empty },
                    { "BarcodeType", dataDec.BarcodeType ?? string.Empty },
                    { "Location", dataDec.Location ?? string.Empty },
                    { "SearchInfo", dataDec.SearchInfo ?? string.Empty },
                    { "ItemName", dataDec.ItemName ?? string.Empty },
                    { "Description", dataDec.Description ?? string.Empty },
                    { "ImageUrls",  dataDec.ImageList??  new List<string>()},
                    { "BackgroundColorHex", entry.BackgroundColorHex ?? string.Empty }
                };

                if (backendDoc == null)
                    await collection.AddAsync(document);
                else
                    await backendDoc.Reference.SetAsync(document, SetOptions.Overwrite);
            }

            // Sync backend → local database
            foreach (var backend in backendEntries)
            {
                var storageId = backend.Key;
                var doc = backend.Value;

                // Entries without photos are valid; empty backend images
                // must not abort sync or erase local photos.
                var images = ReadImagesFromFirestore(doc);

                if (localEntries.TryGetValue(storageId, out var local))
                {
                    // Update existing local entry
                    local.Category = doc.GetValue<string>("Category") ?? local.Category;
                    if (DateTime.TryParse(doc.GetValue<string>("CreatedDate"),
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.RoundtripKind, out var parsedDate))
                        local.CreatedDate = parsedDate;
                    local.BarcodeValue = doc.GetValue<string>("BarcodeValue");
                    local.BarcodeType = doc.GetValue<string>("BarcodeType");
                    local.Location = doc.GetValue<string>("Location");
                    local.SearchInfo = doc.GetValue<string>("SearchInfo");
                    local.ItemName = doc.GetValue<string>("ItemName");
                    local.Description = doc.GetValue<string>("Description");
                    local.BackgroundColorHex = doc.GetValue<string>("BackgroundColorHex") ?? local.BackgroundColorHex;
                    if (images.Count > 0) local.ImageList = images;

                    await _databaseManager.UpdateAsync(local);
                }
                else
                {
                    // Add new local entry; skip malformed legacy docs
                    if (!Guid.TryParse(storageId, out var parsedGuid)) continue;
                    DateTime.TryParse(doc.GetValue<string>("CreatedDate"),
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.RoundtripKind, out var createdDate);
                    var newEntry = new StorageEntry
                    {
                        StorageId = parsedGuid,
                        Category = doc.GetValue<string>("Category"),
                        CreatedDate = createdDate,
                        BarcodeValue = doc.GetValue<string>("BarcodeValue"),
                        BarcodeType = doc.GetValue<string>("BarcodeType"),
                        Location = doc.GetValue<string>("Location"),
                        SearchInfo = doc.GetValue<string>("SearchInfo"),
                        ItemName = doc.GetValue<string>("ItemName"),
                        Description = doc.GetValue<string>("Description"),
                        BackgroundColorHex = doc.GetValue<string>("BackgroundColorHex"),
                        ImageList = images
                    };

                    _databaseManager.BeginTransaction();
                    var addedItem = await _databaseManager.AddAsync(newEntry);
                    if (addedItem != null)
                        _databaseManager.CommitTransaction();
                    else
                        _databaseManager.Rollback();
                }
            }

            // Upgrade safety / zero data loss: NEVER delete local entries
            // merely because they are absent from the backend snapshot
            // (stale/empty/partial backend, just-uploaded entries, legacy
            // docs without StorageId). Explicit user deletes already
            // delete from backend via DeleteAsync.

            return true;
        }

        public async Task<bool> ClearBackendAndSyncLocalDataAsync()
        {
            // Check internet connection
            if (!await _connectivityService.CheckInternetConnectionAvailableAsync())
                return false;

            // Reset only allowed when backend is NOT used
            if (!(await _generalInfoManager.GetGeneralInformationAsync()).IsBackendUsed)
                return false;

            try
            {
                // Create Firestore once
                var firestoreDb = await FirestoreDbFactory.CreateAsync(FirebaseConfig.PROJECT_ID);
                var collection = firestoreDb.Collection("StorageEntries");

                var multiuserId = (await _generalInfoManager.GetGeneralInformationAsync()).MultiUserId;

                //Get backend entries
                var querySnapshot = await collection
                    .WhereEqualTo("MultiuserId", multiuserId)
                    .GetSnapshotAsync();

                if (querySnapshot.Count != 0)
                {
                    //Delete backend entries (batch-safe)
                    const int batchSize = 500;
                    var documents = querySnapshot.Documents;
                    int deletedCount = 0;

                    while (deletedCount < documents.Count)
                    {
                        var batch = firestoreDb.StartBatch();

                        foreach (var document in documents.Skip(deletedCount).Take(batchSize))
                        {

                            // Delete Firestore document
                            batch.Delete(document.Reference);
                        }

                        await batch.CommitAsync();
                        deletedCount += batchSize;
                    }

                }

                //Upload all local entries
                var dbStorage = await _databaseManager.GetListAsync<StorageEntry>();
                if (dbStorage == null || !dbStorage.Any())
                    return false;

                foreach (var entry in dbStorage)
                {
                    dynamic dataDec = entry;
                    var document = new Dictionary<string, object>
                    {
                        { "MultiuserId", multiuserId ?? string.Empty },
                        { "StorageId", _sharedMethodService.ConvertToString(dataDec.StorageId) ?? string.Empty },
                        { "Category", dataDec.Category ?? string.Empty },
                        { "CreatedDate", _sharedMethodService.ConvertToString(dataDec.CreatedDate) ?? string.Empty },
                        { "BarcodeValue", dataDec.BarcodeValue ?? string.Empty },
                        { "BarcodeType", dataDec.BarcodeType ?? string.Empty },
                        { "Location", dataDec.Location ?? string.Empty },
                        { "SearchInfo", dataDec.SearchInfo ?? string.Empty },
                        { "ItemName", dataDec.ItemName ?? string.Empty },
                        { "Description", dataDec.Description ?? string.Empty },
                        { "ImageUrls",  dataDec.ImageList ?? new List<string>() },
                        { "BackgroundColorHex", dataDec.BackgroundColorHex ?? string.Empty }
                    };

                    await collection.AddAsync(document);
                }

                return true;
            }
            catch (Exception ex)
            {
                // Centralized error handling
                Console.WriteLine(
                    $"SynchronizeAppByResetBackendAsync failed for MultiUserId : {ex}");

                return false;
            }
        }

        public async Task<bool> DeleteDataFromBackendAsync()
        {
            if (!await _connectivityService.CheckInternetConnectionAvailableAsync())
                return false;

            if (!(await _generalInfoManager.GetGeneralInformationAsync()).IsBackendUsed)
                return false;

            try
            {
                //cancel subscription
                await _subscriptionService.CancelSubscriptionAsync();

                var firestoreDb = await FirestoreDbFactory.CreateAsync(FirebaseConfig.PROJECT_ID);
                var multiuserId = (await _generalInfoManager.GetGeneralInformationAsync()).MultiUserId;

                var collections = new[] { "StorageEntries", "Orders" };

                foreach (var collectionName in collections)
                    await DeleteCollectionByMultiuserIdAsync(firestoreDb, collectionName, multiuserId);

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to clear backend data for MultiUserId: {ex}");
                return false;
            }
        }

        public async Task<bool> SyncSubscriptionFromFirebaseAsync(string multiuserId)
        {
            // Check internet connection
            if (!await _connectivityService.CheckInternetConnectionAvailableAsync())
                return false;

            if (string.IsNullOrWhiteSpace(multiuserId)) return false;
            try
            {
                // Firestore setup
                var firestoreDb = await FirestoreDbFactory.CreateAsync(FirebaseConfig.PROJECT_ID);
                var collection = firestoreDb.Collection("Subscriptions");

                // Fetch backend subscriptions
                var querySnapshot = await collection
                    .WhereEqualTo("MultiuserId", multiuserId)
                    .GetSnapshotAsync();

                if (querySnapshot.Count == 0)
                    return false; // No subscription data in backend

                var doc = querySnapshot.Documents[0];
                var customerId = doc.GetValue<string>("CustomerId");

                // Check if local database has this subscription
                var localSubDb = (await _databaseManager.GetListAsync<SubscriptionEntity>())
                                 ?.FirstOrDefault(x => x.CustomerId == customerId);

                if (localSubDb == null)
                {
                    // Insert new subscription
                    localSubDb = new SubscriptionEntity
                    {
                        IsSubscribed = doc.ContainsField("IsSubscribed") ? doc.GetValue<bool>("IsSubscribed") : false,
                        SubscriptionId = doc.ContainsField("SubscriptionId") ? doc.GetValue<string>("SubscriptionId") : string.Empty,
                        CustomerId = doc.ContainsField("CustomerId") ? doc.GetValue<string>("CustomerId") : string.Empty,
                        Email = doc.ContainsField("Email") ? doc.GetValue<string>("Email") : string.Empty,
                    };

                    if (doc.ContainsField("CreatedAt"))
                    {
                        var createdDateStr = doc.GetValue<string>("CreatedAt");
                        if (DateTimeOffset.TryParse(createdDateStr, out var dto))
                            localSubDb.CreatedAt = dto.UtcDateTime;
                    }

                    _databaseManager.BeginTransaction();

                    var addItem = await _databaseManager.AddAsync(localSubDb);
                    if (addItem != null) 
                    {
                        _databaseManager.CommitTransaction(); 
                    }

                    else 
                    { 
                        _databaseManager.Rollback(); 
                    }
                        
                }
                else
                {
                    // Update existing subscription
                    localSubDb.IsSubscribed = doc.ContainsField("IsSubscribed") ? doc.GetValue<bool>("IsSubscribed") : localSubDb.IsSubscribed;
                    localSubDb.SubscriptionId = doc.ContainsField("SubscriptionId") ? doc.GetValue<string>("SubscriptionId") : localSubDb.SubscriptionId;
                    localSubDb.CustomerId = doc.ContainsField("CustomerId") ? doc.GetValue<string>("CustomerId") : localSubDb.CustomerId;
                    localSubDb.Email = doc.ContainsField("Email") ? doc.GetValue<string>("Email") : localSubDb.Email;

                    if (doc.ContainsField("CreatedAt"))
                    {
                        var createdDateStr = doc.GetValue<string>("CreatedAt");
                        if (DateTimeOffset.TryParse(createdDateStr, out var dto)) 
                        { 
                            localSubDb.CreatedAt = dto.UtcDateTime; 
                        }
                            
                    }

                    await _databaseManager.UpdateAsync(localSubDb);
                }

                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"SyncSubscriptionFromFirebaseAsync failed: {ex}");
                return false;
            }
        }


        private static async Task DeleteCollectionByMultiuserIdAsync(
            FirestoreDb firestoreDb, string collectionName, string multiuserId)
        {
            const int batchSize = 500;

            var snapshot = await firestoreDb
                .Collection(collectionName)
                .WhereEqualTo("MultiuserId", multiuserId)
                .GetSnapshotAsync();

            if (snapshot.Count == 0)
                return;

            var documents = snapshot.Documents;

            for (int offset = 0; offset < documents.Count; offset += batchSize)
            {
                var batch = firestoreDb.StartBatch();

                foreach (var document in documents.Skip(offset).Take(batchSize))
                    batch.Delete(document.Reference);

                await batch.CommitAsync();
            }
        }

        private bool CompareImageLists(IList<byte[]> localImages, IList<byte[]> backendImages)
        {
            localImages ??= new List<byte[]>();
            backendImages ??= new List<byte[]>();
            if (localImages.Count != backendImages.Count)
                return false;

            for (int i = 0; i < localImages.Count; i++)
            {
                if (!localImages[i].SequenceEqual(backendImages[i]))
                    return false;
            }

            return true;
        }

        private List<byte[]> ReadImagesFromFirestore(DocumentSnapshot doc)
        {
            var images = new List<byte[]>();

            if (!doc.ContainsField("ImageUrls"))
                return images;

            var rawList = doc.GetValue<IList<object>>("ImageUrls");
            if (rawList == null) return images;

            foreach (var item in rawList)
            {
                try
                {
                switch (item)
                {
                    case string base64:
                        if (!string.IsNullOrWhiteSpace(base64))
                            images.Add(Convert.FromBase64String(base64));
                        break;

                    case byte[] bytes:
                        images.Add(bytes);
                        break;

                    case Blob blob:
                        // Try these different approaches for different SDK versions
                        byte[] blobBytes = null;

                        // Approach 1: Check if ToByteArray() exists (older versions)
                        var toByteArrayMethod = blob.GetType().GetMethod("ToByteArray");
                        if (toByteArrayMethod != null)
                        {
                            blobBytes = (byte[])toByteArrayMethod.Invoke(blob, null);
                        }
                        // Approach 2: Check if ByteString property exists (some versions)
                        else if (blob.GetType().GetProperty("ByteString") != null)
                        {
                            dynamic dynamicBlob = blob;
                            var byteString = dynamicBlob.ByteString;
                            blobBytes = byteString.ToByteArray();
                        }
                        // Approach 3: Check if Bytes property exists (some versions)
                        else if (blob.GetType().GetProperty("Bytes") != null)
                        {
                            dynamic dynamicBlob = blob;
                            var memory = (ReadOnlyMemory<byte>)dynamicBlob.Bytes;
                            blobBytes = memory.ToArray();
                        }
                        else
                        {
                            throw new InvalidOperationException(
                                $"Unable to convert Blob to byte array. Available properties: " +
                                string.Join(", ", blob.GetType().GetProperties().Select(p => p.Name))
                            );
                        }

                        images.Add(blobBytes);
                        break;

                    default:
                        // Legacy/unknown image shape: skip, never crash sync.
                        break;
                }
                }
                catch { /* skip malformed legacy image, keep the entry */ }
            }

            return images;
        }

        public async Task<bool> SyncYourOrdersFromFirebaseAsync()
        {
            try { return await SyncYourOrdersCoreAsync(); }
            catch (Exception ex)
            {
                Console.WriteLine($"SyncYourOrdersFromFirebaseAsync failed, local data kept: {ex}");
                return false;
            }
        }

        private async Task<bool> SyncYourOrdersCoreAsync()
        {
            // Check internet connection
            var isInternetConnectionAvailable = await _connectivityService.CheckInternetConnectionAvailableAsync();
            if (!isInternetConnectionAvailable)
                return false;

            // Get local order entries
            var dbOrder = await _databaseManager.GetListAsync<YoursOrderData>() ?? new List<YoursOrderData>();

            // Get backend Firestore entries
            var db = await FirestoreDbFactory.CreateAsync(FirebaseConfig.PROJECT_ID);
            var collection = db.Collection("Orders");

            var multiuserId = (await _generalInfoManager.GetGeneralInformationAsync()).MultiUserId;
            if (string.IsNullOrWhiteSpace(multiuserId)) return false;

            var querySnapshot = await collection
                .WhereEqualTo("MultiuserId", multiuserId)
                .GetSnapshotAsync();

            // Early return if both local and backend are empty
            if ((!dbOrder.Any()) && querySnapshot.Count == 0)
                return false;

            // Convert local list to dictionary for fast lookup
            var localOrdersById = dbOrder
                .Where(x => !string.IsNullOrEmpty(x.OrderId))
                .GroupBy(x => x.OrderId)
                .ToDictionary(g => g.Key, g => g.First());

            bool hasChanges = false;

            foreach (var document in querySnapshot.Documents)
            {
                if (!document.ContainsField("OrderId"))
                    continue;

                string orderId = document.GetValue<string>("OrderId");

                if (!localOrdersById.TryGetValue(orderId, out var localOrder))
                    continue;

                // Get backend values safely
                string backendShipmentTracking = document.ContainsField("ShipmentTracking")
                    ? document.GetValue<string>("ShipmentTracking")
                    : localOrder.ShipmentTracking;

                string backendStatusOfOrder = document.ContainsField("StatusOfOrder")
                    ? document.GetValue<string>("StatusOfOrder")
                    : localOrder.StatusOfOrder;

                // Only update if different
                bool shipmentChanged = localOrder.ShipmentTracking != backendShipmentTracking;
                bool statusChanged = localOrder.StatusOfOrder != backendStatusOfOrder;

                if (shipmentChanged || statusChanged)
                {
                    localOrder.ShipmentTracking = backendShipmentTracking;
                    localOrder.StatusOfOrder = backendStatusOfOrder;

                    await _databaseManager.UpdateAsync(localOrder);
                    hasChanges = true;
                }
            }

            return hasChanges;
        }
    }
}
