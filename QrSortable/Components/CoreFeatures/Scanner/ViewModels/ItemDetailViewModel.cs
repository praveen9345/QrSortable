namespace QrSortable.Components.CoreFeatures.Scanner.ViewModels
{
    using CommunityToolkit.Mvvm.ComponentModel;
    using CommunityToolkit.Mvvm.Input;
    using Microsoft.Maui.Graphics;
    using Microsoft.Maui.Graphics.Platform;
    using QrSortable.Components.CoreFeatures.Cloud;
    using QrSortable.Components.CoreFeatures.Cloud.BackendCommunication;
    using QrSortable.Components.CoreFeatures.DataManagement.Backend;
    using QrSortable.Components.CoreFeatures.DataManagement.Backend.Helper;
    using QrSortable.Components.CoreFeatures.DataManagement.General;
    using QrSortable.Components.CoreFeatures.DataManagement.General.Models;
    using QrSortable.Components.CoreFeatures.Scanner.Models;
    using QrSortable.Components.PlatformUtils;
    using QrSortable.Components.PlatformUtils.Models;
    using QrSortable.Components.PlatformUtils.Wrappers;
    using QrSortable.Components.UiFunctionality.Localization;
    using QrSortable.Components.UiFunctionality.Navigation.ViewModels;
    using QrSortable.Components.UiFunctionality.Notification;
    using QrSortable.Components.UiFunctionality.Notification.Models;
    using SkiaSharp;
    using System.Collections.ObjectModel;


    /// <summary>
    ///     The view model of the ItemDetailView screen.
    /// </summary>
    public partial class ItemDetailViewModel : BaseViewModel<StorageEntry>
    {
        private readonly IDatabaseManager _databaseManager;
        private readonly IFilePickerService _filePickerService;
        private readonly IImageService _imageService;
        private readonly IToastService _toastService;
        private readonly IBackendCommunicationService _backendCommunicationService;
        private readonly IBackendDatabaseManager _backendDatabaseManager;
        private readonly IConnectivityService _connectivityService;
        private readonly ISharedMethodService _sharedMethodService;
        private readonly IBackendDatabaseHelper _backendDatabaseHelper;
        private readonly IPermissionService _permissionService;
        private readonly IMauiEssentialsWrapper _mauiEssentialsWrapper;
        private readonly ISuggestionService _suggestions;

        private List<byte[]> _imageArrayDb = new List<byte[]>();
        private StorageEntry _storageData;
        private bool _isUpdateItem;
        private Guid _storageUpdateItemId;
        private bool _isClosing;
        private readonly SemaphoreSlim _saveSemaphore = new(1, 1);
        // Guards item-photo capture: ForceFrameCapture can emit repeated
        // frames; accept exactly one, and never leave the capture tap
        // silently doing nothing (timeout -> visible alert + reset).
        private bool _capturePending;

        /// <summary>
        /// A collection of images associated with the storage entry.
        /// </summary>
        public ObservableCollection<Images> ImageArray { get; set; }

        /// <summary>
        ///     Initializes a new instance of the <see cref="ItemDetailViewModel" />.
        /// </summary>
        /// <param name="databaseManager">An instance of <see cref="IDatabaseManager" /> 
        /// used for managing database operations.</param>
        /// <param name="toastService">The IToastService instance used for displaying toast notifications.</param>
        public ItemDetailViewModel(IDatabaseManager databaseManager, IImageService imageService,
            IFilePickerService filePickerService, IToastService toastService, IBackendCommunicationService backendCommunicationService,
            IBackendDatabaseManager backendDatabaseManager, IConnectivityService connectivityService, ISharedMethodService sharedMethodService,
            IBackendDatabaseHelper backendDatabaseHelper, IPermissionService permissionService, IMauiEssentialsWrapper mauiEssentialsWrapper, 
            ISuggestionService suggestion)
        {
            IsBackNavigationEnabled = true;
            _databaseManager = databaseManager;
            _imageService = imageService;
            _filePickerService = filePickerService;
            _toastService = toastService;
            _backendCommunicationService = backendCommunicationService;
            _backendDatabaseManager = backendDatabaseManager;
            _connectivityService = connectivityService;
            _sharedMethodService = sharedMethodService;
            _backendDatabaseHelper = backendDatabaseHelper;
            _permissionService = permissionService;
            _mauiEssentialsWrapper = mauiEssentialsWrapper;

            ImageArray = new ObservableCollection<Images>();
            _suggestions = suggestion;
        }

        /// <summary>
        /// Initializes the component asynchronously, ensuring proper initialization of general information
        /// and notification permissions.
        /// </summary>
        /// <returns>An awaitable task.</returns>
        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            // CAMERA PERMISSION
            var cameraStatus = await _permissionService.CheckPermissionStatusAsync(Permission.Camera);
            if (cameraStatus != PermissionStatus.Granted)
            {
                cameraStatus = await _permissionService.RequestPermissionAsync(Permission.Camera);
                if (cameraStatus == PermissionStatus.Denied || cameraStatus == PermissionStatus.Restricted)
                {
                    await HandleDeniedPermission();
                    IsCameraEnabled = false;
                    return;
                }
            }

            // NOTIFICATION PERMISSION (optional)
            //var notificationStatus = await _permissionService.CheckPermissionStatusAsync(Permission.Notification);
            //if (notificationStatus != PermissionStatus.Granted)
            //{
            //    await _permissionService.RequestPermissionAsync(Permission.Notification);
            //}

            IsCameraEnabled = true;
        }

        [ObservableProperty]
        private string _itemName;

        [ObservableProperty]
        private string _itemDescription;

        [ObservableProperty]
        private bool _isCameraEnabled;

        [ObservableProperty]
        private bool _isCameraCapture;

        [ObservableProperty]
        private bool _isCameraCaptureVisable;

        [ObservableProperty]
        private string _savingMessage;

        [ObservableProperty]
        private bool _isBusy;


        /// <summary>
        ///     Prepares the viewmode with an storage raw data.
        /// </summary>
        /// <param name="storageData">The string storage data.</param>
        public async override void Prepare(StorageEntry storageData)
        {
            _storageData = storageData;

            if (_storageData == null)
            {
                Console.WriteLine("Error: ItemDetailViewModel.Prepare: storageData is null");
                return;
            }
            _ = _suggestions.EnsureBuiltAsync();

            if (!string.IsNullOrWhiteSpace(_storageData.ItemName) && !string.IsNullOrWhiteSpace(_storageData.Description))
            {
                _isUpdateItem = true;
                ItemName = _storageData.ItemName;
                ItemDescription = _storageData.Description;
                _storageUpdateItemId = _storageData.StorageId;

                if (_storageData.ImageList != null && _storageData.ImageList.Count > 0)
                {
                    foreach (var imageBytes in _storageData.ImageList)
                    {
                        _imageArrayDb.Add(imageBytes);
                        var imageSource = await ConvertToFileImageSource(imageBytes);
                        ImageArray.Add(new Images()
                        {
                            Image = imageSource,
                            Rotate = 0
                        });
                    }
                }
            }
        }

        [ObservableProperty]
        private IReadOnlyList<string> _activeSuggestions = Array.Empty<string>();

        private SuggestionField? _activeField;
        public event Action<SuggestionField>? FocusRequested;

        public void SetActiveField(SuggestionField field)
        {
            _activeField = field;
            RefreshSuggestions();
        }

        partial void OnItemNameChanged(string value) => RefreshSuggestions();
        partial void OnItemDescriptionChanged(string value) => RefreshSuggestions();

        private void RefreshSuggestions()
        {
            var category = _storageData?.Category;
            var location = _storageData?.Location;

            switch (_activeField)
            {
                // The name cannot be changed when editing, so no name chips there
                case SuggestionField.ItemName when !_isUpdateItem:
                    ActiveSuggestions = _suggestions.Suggest(
                        SuggestionField.ItemName, ItemName,
                        (SuggestionField.Category, category),
                        (SuggestionField.Location, location));
                    break;

                case SuggestionField.Description:
                    var used = ItemDescription ?? string.Empty;
                    ActiveSuggestions = _suggestions.Suggest(
                            SuggestionField.Description, LastSegment(used),
                            (SuggestionField.ItemName, ItemName),
                            (SuggestionField.Category, category))
                        .Where(s => !used.Contains(s, StringComparison.OrdinalIgnoreCase))
                        .ToArray();
                    break;

                default:
                    ActiveSuggestions = Array.Empty<string>();
                    break;
            }
        }

        [RelayCommand]
        private void ApplySuggestion(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            switch (_activeField)
            {
                case SuggestionField.ItemName:
                    ItemName = text;
                    _activeField = SuggestionField.Description;
                    FocusRequested?.Invoke(SuggestionField.Description);
                    break;

                case SuggestionField.Description:
                    // chips can be combined: "New, Fragile, "
                    ItemDescription = ReplaceLastSegment(ItemDescription, text);
                    break;
            }
            RefreshSuggestions();
        }

        private static string LastSegment(string? s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var i = s.LastIndexOf(',');
            return (i >= 0 ? s[(i + 1)..] : s).Trim();
        }

        private static string ReplaceLastSegment(string? s, string text)
        {
            s ??= string.Empty;
            var i = s.LastIndexOf(',');
            var prefix = i >= 0 ? s[..(i + 1)] + " " : string.Empty;
            return prefix + text + ", ";
        }

        public override void ViewAppearing()
        {
            base.ViewAppearing();
            IsCameraEnabled = true;
            IsCameraCapture = false;
            IsCameraCaptureVisable = false;
            _capturePending = false;
        }

        public override void ViewDisappearing()
        {
            base.ViewDisappearing();
            IsCameraEnabled = false;
            IsCameraCapture = false;
            IsCameraCaptureVisable = false;

        }


        public AsyncRelayCommand CameraCommand => new AsyncRelayCommand(async () =>
        {
            if (!IsCameraEnabled)
            {
                await DialogService.ShowAlertDialog(AppResources.ItemDetailViewModel_CameraPermission,
                    AppResources.Dialog_OK_Text);
                return;
            }
            if (_capturePending)
                return;

            _capturePending = true;
            // Toggle edge so the library always sees a fresh request.
            IsCameraCapture = false;
            IsCameraCapture = true;

            // Visible feedback instead of silent nothing if no frame
            // arrives (e.g. camera stalled): alert + reset so the user
            // can tap capture again or use gallery upload.
            await Task.Delay(TimeSpan.FromSeconds(6));
            if (_capturePending)
            {
                _capturePending = false;
                IsCameraCapture = false;
                await DialogService.ShowAlertDialog(AppResources.ItemDetailViewModel_NotCapture,
                    AppResources.Dialog_OK_Text);
            }
        });

        public AsyncRelayCommand<object> ImageCapturedCommand => new AsyncRelayCommand<object>(async (image) =>
        {
            if (!IsCameraEnabled) return;
            if (!_capturePending) return; // duplicate forced frame
            _capturePending = false;

            if (image is PlatformImage platformImage)
            {
                byte[] jpegCaptureImages = Array.Empty<byte>();
                var result = (bool)await DialogService.ShowActivityIndicatorAndReturnResult(AppResources.General_LoadingText,
                 async () =>
                 {
                     jpegCaptureImages = await _imageService.PlatformImageConvertAsync(platformImage);

                     return true;
                 });

                if (!result || jpegCaptureImages.Length == 0)
                {
                    await DialogService.ShowAlertDialog(AppResources.ItemDetailViewModel_NotCapture,
                        AppResources.Dialog_OK_Text);
                }
                else
                {
                    // 1. Compress the camera capture first
                    jpegCaptureImages = CompressAndResizeImage(jpegCaptureImages);
                    jpegCaptureImages = RotateImage90(jpegCaptureImages);

                    // 2. Check total 1MB limit
                    if (await IsWithinSizeLimit(jpegCaptureImages))
                    {
                        _imageArrayDb.Add(jpegCaptureImages);

                        var imageSource = await ConvertToFileImageSource(jpegCaptureImages);

                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            ImageArray.Add(new Images()
                            {
                                Image = imageSource,
                                Rotate = 0
                            });
                        });

                    }
                }

            }
            else
            {
                Console.WriteLine("ItemDetailViewModel: Invalid image data. Expected a PlatformImage.");
                await DialogService.ShowAlertDialog(AppResources.ItemDetailViewModel_NotCapture,
                    AppResources.Dialog_OK_Text);
            }

            IsCameraCapture = IsCameraCaptureVisable = false;
        });

        public AsyncRelayCommand AddItemImagesCommand => new AsyncRelayCommand(async () =>
        {

            if (_imageArrayDb != null && _imageArrayDb.Count >= 4)
            {
                await DialogService.ShowAlertDialog(AppResources.ItemDetailViewModel_ImageAdded,
                    AppResources.Dialog_OK_Text
                );
                return;
            }

            var picture = (int)await DialogService.ShowPhotoSelectionDialog();

            if (picture == (int)PhotoSelectionResponse.Camera)
            {

                var cameraPermission = await _permissionService.RequestPermissionAsync(Permission.Camera);
                if (cameraPermission != PermissionStatus.Granted)
                {
                    await HandleDeniedPermission();
                    return;
                }

                IsCameraCapture = false;
                _capturePending = false;
                IsCameraEnabled = IsCameraCaptureVisable = true;
            }

            if (picture == (int)PhotoSelectionResponse.Gallery)
            {

                Stream photo = await _filePickerService.ImageAsync();

                if (photo != null)
                {

                    byte[] photoBytes;

                    using (var ms = new MemoryStream())
                    {
                        await photo.CopyToAsync(ms);
                        photoBytes = ms.ToArray();
                    }

                    var byteImage = await _imageService.ConvertToJpegBytes(new MemoryStream(photoBytes));

                    if (byteImage != null && byteImage.Length > 0)
                    {
                        byteImage = CompressAndResizeImage(byteImage);

                        if (await IsWithinSizeLimit(byteImage))
                        {
                            _imageArrayDb.Add(byteImage);

                            var imageSource = await ConvertToFileImageSource(byteImage);
                            var newImage = new Images()
                            {
                                Image = imageSource,
                                Rotate = 0
                            };

                            ImageArray.Add(newImage);
                        }
                    }
                }
                else
                {
                    await DialogService.ShowAlertDialog(AppResources.ItemDetailViewModel_NotAbleToPick, 
                        AppResources.Dialog_OK_Text);
                }
            }
        });

        public AsyncRelayCommand SaveCommand => new AsyncRelayCommand(async () =>
        {
            if (!await _saveSemaphore.WaitAsync(0))
                return;

            try
            {
                IsBusy = true;
                await Task.Yield(); // optional, helps UI disable button immediately

                ItemDescription = (ItemDescription ?? string.Empty).Trim().TrimEnd(',', ' ');

                // ===========================
                // VALIDATION
                // ===========================
                if (string.IsNullOrWhiteSpace(ItemName) || string.IsNullOrWhiteSpace(ItemDescription))
                {
                    await DialogService.ShowAlertDialog(
                        AppResources.ItemDetailViewModel_EmptyFieldError, AppResources.Dialog_OK_Text
                    );
                    return;
                }

                // Require at least 1 image
                if (_imageArrayDb == null || _imageArrayDb.Count < 1)
                {
                    await DialogService.ShowAlertDialog(
                        AppResources.ItemDetailViewModel_AddOneImage, AppResources.Dialog_OK_Text
                    );
                    return;
                }

                try
                {
                    SavingMessage = AppResources.ItemDetailViewModel_SevingMessageText;

                    var allItems = await _databaseManager.GetAllAsync<StorageEntry>();
                    if (allItems == null)
                    {
                        SavingMessage = "";
                        await DialogService.ShowAlertDialog(AppResources.ItemDetailViewModel_NotAbleToRetrieveData,
                            AppResources.Dialog_OK_Text);
                        return;
                    }

                    // ===========================
                    // UPDATE EXISTING ITEM
                    // ===========================
                    if (_isUpdateItem)
                    {
                        var item = allItems.FirstOrDefault(i => i.StorageId == _storageUpdateItemId);
                        if (item == null)
                        {
                            SavingMessage = "";
                            Console.WriteLine("Error: SaveCommand: Could not find the item to update.");
                            await DialogService.ShowAlertDialog(AppResources.ItemDetailViewModel_ItemNotFound,
                                AppResources.Dialog_OK_Text);
                            return;
                        }

                        // Prevent changing the item name
                        if (item.ItemName != ItemName)
                        {
                            await DialogService.ShowAlertDialog(
                                string.Format(AppResources.ItemDetailViewModel_CanNotBeModified, ItemName),
                                AppResources.Dialog_OK_Text
                            );
                            ItemName = item.ItemName;
                            return;
                        }

                        try
                        {
                            // Prepare updated fields
                            item.Description = ItemDescription;
                            item.ImageList = _imageArrayDb.ToList();
                            item.SearchInfo =
                                $"{item.Category}|{item.CreatedDate}|{item.BarcodeValue}|{item.BarcodeType}|{item.Location}|{ItemName}|{ItemDescription}";

                            // Perform update (no explicit transaction needed)
                            var updatedItem = await _databaseManager.UpdateAsync(item);
                            if (updatedItem != null)
                            {
                                if (!await _connectivityService.CheckInternetConnectionAvailableAsync())
                                {
                                    var dto = _backendDatabaseHelper.CreateDtoStorageEntryBackendData(item, "true");
                                    await _backendDatabaseManager.UpdateAsync(dto);
                                }
                                else
                                {
                                    await _backendCommunicationService.UpdateAsync(item);
                                }

                                await _toastService.DisplayToast(AppResources.ItemDetailViewModel_SuccessfullyUpdate);

                                if (!_isClosing)
                                {
                                    _isClosing = true;
                                    await NavigationService.Close();
                                }

                            }
                            else
                            {
                                await DialogService.ShowAlertDialog(AppResources.ItemDetailViewModel_DataCouldNotUpdate,
                                    AppResources.Dialog_OK_Text);
                            }
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"SaveCommand: Exception during update: {ex}");
                            SavingMessage = "";
                            await DialogService.ShowAlertDialog(
                                AppResources.ItemDetailViewModel_UnexpectedErrorUpdate,
                                AppResources.Dialog_OK_Text
                            );
                        }

                        return;
                    }

                    // ===========================
                    // ADD NEW ITEM
                    // ===========================
                    if (_storageData == null)
                    {
                        Console.WriteLine("Error: SaveCommand: _storageData is null");
                        SavingMessage = "";
                        await DialogService.ShowAlertDialog(
                            AppResources.ItemDetailViewModel_UnexpectedStorage,
                            AppResources.Dialog_OK_Text
                        );
                        return;
                    }

                    // Check for duplicate item name
                    var isDuplicate = allItems.Any(i => i.ItemName == ItemName);
                    if (isDuplicate)
                    {
                        SavingMessage = "";
                        await DialogService.ShowAlertDialog(
                            string.Format(AppResources.ItemDetailViewModel_ItemAlreadyExists, ItemName),
                            AppResources.Dialog_OK_Text
                        );
                        ItemName = string.Empty;
                        return;
                    }

                    try
                    {
                        _databaseManager.BeginTransaction();

                        _storageData.CreatedDate = DateTime.UtcNow;
                        _storageData.Category = _storageData.Category.Trim().ToUpperInvariant();
                        _storageData.ItemName = ItemName;
                        _storageData.Description = ItemDescription;
                        _storageData.ImageList = _imageArrayDb.ToList();
                        _storageData.SearchInfo =
                            $"{_storageData.Category}|{_storageData.CreatedDate}|{_storageData.BarcodeValue}|{_storageData.BarcodeType}|{_storageData.Location}|{ItemName}|{ItemDescription}";

                        var addedItem = await _databaseManager.AddAsync(_storageData);

                        if (addedItem != null)
                        {
                            _databaseManager.CommitTransaction();

                            _suggestions.RecordSaved(_storageData);

                            if (!await _connectivityService.CheckInternetConnectionAvailableAsync())
                            {
                                var dto = _backendDatabaseHelper.CreateDtoStorageEntryBackendData(addedItem, "false");
                                _backendDatabaseHelper.SaveToTheBackendAsync(dto);
                            }
                            else
                            {
                                // send to backend (DtoStorageEntryModel)
                                await _backendCommunicationService.InsertAsync(_storageData);
                            }
                            await _toastService.DisplayToast(AppResources.ItemDetailViewModel_SuccessSaved);

                            if (!_isClosing)
                            {
                                _isClosing = true;
                                await NavigationService.Close();
                            }
                        }
                        else
                        {
                            SavingMessage = "";
                            _databaseManager.Rollback();
                            Console.WriteLine("SaveCommand: AddAsync returned null - rollback performed.");
                            await DialogService.ShowAlertDialog(AppResources.Dialog_DataCouldNoBeSaved,
                                AppResources.Dialog_OK_Text);
                        }
                    }
                    catch (Exception ex)
                    {
                        SavingMessage = "";
                        _databaseManager.Rollback();
                        Console.WriteLine($"SaveCommand: Exception during add: {ex}");
                        await DialogService.ShowAlertDialog(
                            AppResources.BankTransferViewModel_SaveErrorMsg, AppResources.Dialog_OK_Text
                        );
                    }
                }
                catch (Exception ex)
                {
                    SavingMessage = "";
                    Console.WriteLine($"SaveCommand: Unexpected exception: {ex}");
                    await DialogService.ShowAlertDialog(
                        AppResources.ItemDetailViewModel_UnexpectedErrorProcessing,
                        AppResources.Dialog_OK_Text
                    );
                }

            }
            finally
            {
                IsBusy = false;
                _saveSemaphore.Release();
            }
          
        });

        private async Task<ImageSource> ConvertToFileImageSource(byte[] bytes)
        {
            var fileName = $"{Guid.NewGuid()}.jpg";
            var path = Path.Combine(FileSystem.CacheDirectory, fileName);

            await File.WriteAllBytesAsync(path, bytes);

            return ImageSource.FromFile(path);
        }

        private static byte[] ReadStreamToBytes(Stream stream)
        {
            if (stream.CanSeek) stream.Position = 0;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }


        public byte[] RotateImage90(byte[] imageBytes)
        {
            using var inputStream = new SKMemoryStream(imageBytes);
            using var original = SKBitmap.Decode(inputStream);

            var rotated = new SKBitmap(original.Height, original.Width);

            using (var canvas = new SKCanvas(rotated))
            {
                canvas.Translate(rotated.Width, 0);
                canvas.RotateDegrees(90);
                canvas.DrawBitmap(original, 0, 0);
            }

            using var image = SKImage.FromBitmap(rotated);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);

            using var ms = new MemoryStream();
            data.SaveTo(ms);

            return ms.ToArray();
        }

        public static byte[] CompressAndResizeImage(byte[] imageBytes)
        {
            int maxBytes = 524288; // 0.5 MB
            if (imageBytes.Length <= maxBytes) return imageBytes;

            // 1. Load the image using the platform-native engine
            IImage image = PlatformImage.FromStream(new MemoryStream(imageBytes));

            float quality = 0.9f;
            byte[] result = imageBytes;
            float scale = 0.9f;

            // 2. Loop to reduce size (scaling and compression)
            while (result.Length > maxBytes && (quality > 0.2f || scale > 0.1f))
            {
                // Resize the image natively
                var newWidth = (int)(image.Width * scale);
                var newHeight = (int)(image.Height * scale);

                using var resizedImage = image.Resize(newWidth, newHeight, ResizeMode.Fit);

                using (var ms = new MemoryStream())
                {
                    // Save as JPEG with the specified quality
                    resizedImage.Save(ms, ImageFormat.Jpeg, quality);
                    result = ms.ToArray();
                }

                // Gradually drop scale and quality
                quality -= 0.1f;
                scale -= 0.1f;
            }

            return result;
        }

        private async Task<bool> IsWithinSizeLimit(byte[] newImage)
        {
            long currentTotalSize = _imageArrayDb.Sum(x => (long)x.Length);
            long maxAllowedSize = 1024 * 1024; // 1MB

            if (currentTotalSize + newImage.Length > maxAllowedSize)
            {
                await DialogService.ShowAlertDialog(
                    AppResources.ItemDetailViewModel_OneMBData,AppResources.Dialog_OK_Text);
                return false;
            }
            return true;
        }

        private async Task HandleDeniedPermission()
        {
            bool openSettings = await DialogService.ShowRequestDialog(
                AppResources.ItemDetailViewModel_CameraPermissionRequired,
                AppResources.Dialog_Cancel_Text,AppResources.ItemDetailViewModel_OpenSettings);

            if (openSettings)
            {
                AppInfo.ShowSettingsUI();   // Opens app settings page
            }

        }
    }
}