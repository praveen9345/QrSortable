namespace QrSortable.Components.CoreFeatures.Cloud.BackendCommunication
{
    using QrSortable.Components.CoreFeatures.Cloud.BackendCommunication.Models;

    public interface IBackendCommunicationService
    {
        Task<bool> ValidateMultiuserIdAsync(string multiuserId);

        // true = id already has cloud documents, false = checked and
        // free, null = could not check (offline/error). Used only for
        // collision avoidance when generating a new short MultiuserId.
        Task<bool?> IsMultiuserIdInUseAsync(string multiuserId);
        Task<bool> InsertAsync<T>(T data, bool isFrombackendSync = false);

        Task<bool> UpdateAsync<T>(T data, bool isFrombackendSync = false);

        Task<T?> GetAsync<T>(string id) where T : FirestoreData, new();

        Task<bool> DeleteAsync<T>(T data, bool isFrombackendSync = false);

        Task<List<T>> GetAllAsync<T>() where T : FirestoreData, new();

        Task<List<T>> GetByMultiuserIdAsync<T>(string multiuserId) where T : FirestoreData, new();

    }
}














