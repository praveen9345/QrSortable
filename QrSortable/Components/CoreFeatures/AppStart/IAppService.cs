namespace QrSortable.Components.CoreFeatures.AppStart
{
    /// <summary>
    /// Represents an application service interface with a method for starting the service asynchronously.
    /// </summary>
    public interface IAppService
    {
        /// <summary>
        /// Performs necessary actions to start the application service asynchronously.
        /// </summary>
        /// <returns>A task representing the asynchronous operation.</returns>
        Task OnStartAsync();

        /// <summary>
        /// Routes to the deterministic first screen: Select Language when
        /// onboarding has not started, otherwise Home. Safe to call from the
        /// startup safety net; only the first call navigates.
        /// </summary>
        Task NavigateToFirstViewAsync();
    }

}