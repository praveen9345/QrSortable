namespace QrSortable.Components.CoreFeatures.Cloud.AccessManagement
{
    using System.Threading.Tasks;
    using QrSortable.Components.CoreFeatures.Cloud.AccessManagement.Proxy;

    public static class FirestoreDbFactory
    {
        // No Admin SDK key in the app: Firestore is reached over REST and
        // every query is scoped by MultiuserId (see FirestoreRestClient).
        public static Task<FirestoreDb> CreateAsync(string projectId) =>
            Task.FromResult(new FirestoreDb(projectId));
    }
}
