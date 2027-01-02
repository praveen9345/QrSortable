namespace QrSortable.Components.CoreFeatures.CodeGenerator.ViewModels
{
    using CommunityToolkit.Mvvm.ComponentModel;
    using CommunityToolkit.Mvvm.Input;
    using QrSortable.Components.CoreFeatures.CodeGenerator;
    using QrSortable.Components.CoreFeatures.CodeGenerator.Models;
    using QrSortable.Components.CoreFeatures.DataManagement.General;
    using QrSortable.Components.CoreFeatures.OrdersPayments.Views;
    using QrSortable.Components.PlatformUtils;
    using QrSortable.Components.UiFunctionality.Localization;
    using QrSortable.Components.UiFunctionality.Navigation.ViewModels;
    using QrSortable.Components.UiFunctionality.Notification;
    using System.Collections.ObjectModel;

    /// <summary>
    ///     The view model of the code generator view screen.
    /// </summary>
    public partial class CodeGeneratorViewModel : BaseViewModel<Product>
    {
        private readonly IGeneralInformationManager _generalInformationManager;

        private readonly ISharedMethodService _sharedMethodService;

        private readonly IToastService _toastService;

        private readonly ICodeGeneratorService _codeGeneratorService;

        private readonly IPdfGeneratorService _pdfGeneratorService;

        private const int _priceEachA4Paper = 3;
        private const int _priceEachA5Paper = 2;

        private string _currencySymbol = "€";

        private string? _languageCode;

        private Product _product;

        /// <summary>
        /// .....................
        /// </summary>
        public ObservableCollection<string> PageSelected { get; set; }

        public ObservableCollection<string> Codes { get; set; }

        /// <summary>
        ///     Initializes a new instance of the <see cref="CodeGeneratorViewModel" />.
        /// </summary>
        public CodeGeneratorViewModel(IGeneralInformationManager generalInformationManager,
            ISharedMethodService sharedMethodService, IToastService toastService,
            ICodeGeneratorService codeGeneratorService, IPdfGeneratorService pdfGeneratorService)
        {
            IsBackNavigationEnabled = true;

            _generalInformationManager = generalInformationManager;
            _sharedMethodService = sharedMethodService;
            _toastService = toastService;
            _codeGeneratorService = codeGeneratorService;
            _pdfGeneratorService = pdfGeneratorService;

            PageSelected = new ObservableCollection<string>
            {
                "A4(12 code)",
                "A5(6 code)"
            };

            Codes = new ObservableCollection<string>
            {
                AppResources.CodeGeneratorViewModel_QRcodeText,
                AppResources.CodeGeneratorViewModel_BarcodeText
            };

        }

        /// <summary>
        /// Initializes the component asynchronously, ensuring proper initialization of general information
        /// and notification permissions.
        /// </summary>
        /// <returns>An awaitable task.</returns>
        public override async Task InitializeAsync()
        {
            await base.InitializeAsync();
            var language = (await _generalInformationManager.GetGeneralInformationAsync()).SelectedLanguageCode;
            _languageCode = language;

            _currencySymbol = _sharedMethodService.GetCurrencySymbol(language);
            TotalAmount = _priceEachA4Paper.ToString() + _currencySymbol;
        }

        public override void Prepare(Product parameter)
        {
            _product = parameter;
        }

        /// <summary>
        /// Represents the currently selected demo image in the application.
        /// </summary>
        [ObservableProperty]
        private string _demoImage = "qr_code_demo.png";

        /// <summary>
        /// Represents the currently selected code in the application.
        /// </summary>
        [ObservableProperty]
        private string _selectedCode = AppResources.CodeGeneratorViewModel_QRcodeText;

        /// <summary>
        /// Represents the currently selected tag name in the application.
        /// </summary>
        [ObservableProperty]
        private string _tagName = "";

        /// <summary>
        /// Represents the currently selected color hex code in the application.
        /// </summary>
        [ObservableProperty]
        private string _hexCode = "#000000";

        /// <summary>
        /// Represents the currently color item in the application.
        /// </summary>
        [ObservableProperty]
        private bool _colorVisible = true;

        /// <summary>
        /// Represents the currently number page count in the application.
        /// </summary>
        [ObservableProperty]
        private int _pageCount = 1;


        [ObservableProperty]
        private string _selectedPage = "A4(12 code)";

        /// <summary>
        /// Represents the currently total amount to pay in the application.
        /// </summary>
        [ObservableProperty]
        private string _totalAmount;


        // ------------------------------------------------------------------
        // Tag name suggestions (household / moving / small business) + color presets
        // ------------------------------------------------------------------
        [ObservableProperty]
        private IReadOnlyList<string> _tagSuggestions = Array.Empty<string>();

        private bool _tagNameActive;
        private bool _applyingTagSuggestion;

        /// <summary>Called by the view when the Tag Name entry gets focus.</summary>
        public void SetTagNameActive()
        {
            _tagNameActive = true;
            RefreshTagSuggestions();
        }

        partial void OnTagNameChanged(string value)
        {
            if (!_applyingTagSuggestion) _tagNameActive = true;   // the user is typing
            RefreshTagSuggestions();
        }

        private void RefreshTagSuggestions() =>
            TagSuggestions = _tagNameActive
                ? TagNameSeed.Suggest(TagName, _languageCode)
                : Array.Empty<string>();

        [RelayCommand]
        private void ApplyTagSuggestion(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            _applyingTagSuggestion = true;
            _tagNameActive = false;
            TagName = text;
            _applyingTagSuggestion = false;

            RefreshTagSuggestions();
        }

        [RelayCommand]
        private void ApplyColor(string hex)
        {
            // Barcode labels are whole-label black-and-white: no colour
            // choice applies in barcode mode.
            if (SelectedCode == AppResources.CodeGeneratorViewModel_BarcodeText) { HexCode = "#000000"; return; }
            if (!string.IsNullOrWhiteSpace(hex)) HexCode = hex;
        }

        public AsyncRelayCommand OnSelectionCodeChangedCommand => new AsyncRelayCommand(async () =>
        {
            if (!string.IsNullOrWhiteSpace(SelectedCode))
            {
                if (SelectedCode == AppResources.CodeGeneratorViewModel_QRcodeText)
                {
                    ColorVisible = true;
                    DemoImage = "qr_code_demo.png";

                    PageSelected.Clear();
                    PageSelected.Add("A4(12 code)");
                    PageSelected.Add("A5(6 code)");

                    SelectedPage = "A4(12 code)";
                }
                else if (SelectedCode == AppResources.CodeGeneratorViewModel_BarcodeText)
                {
                    // Barcode labels are whole-label black-and-white:
                    // frame, code, tag, logo, qrsortable.com and bars are
                    // all black, so the colour picker is hidden.
                    ColorVisible = false;
                    HexCode = "#000000";
                    DemoImage = "bar_code_demo.png";

                    PageSelected.Clear();
                    PageSelected.Add("A4(12 code)");
                    PageSelected.Add("A5(6 code)");

                    SelectedPage = "A4(12 code)";
                }

            }
        });

        public AsyncRelayCommand OnSelectionPageTypeChangedCommand => new AsyncRelayCommand(async () =>
        {
            if (!string.IsNullOrWhiteSpace(SelectedPage))
            {
                TotalAmount = (PageCount * GetPriceEachPaper()).ToString() + _currencySymbol;
            }
        });


        public AsyncRelayCommand DecreaseQuantityCommand => new AsyncRelayCommand(async () =>
        {
            if (PageCount > 1)
            {
                PageCount--;

                TotalAmount = (PageCount * GetPriceEachPaper()).ToString() + _currencySymbol;
            }
        });

        public AsyncRelayCommand IncreaseQuantityCommand => new AsyncRelayCommand(async () =>
        {
            if (PageCount >= 5)
            {
                await _toastService.DisplayToast(AppResources.CodeGeneratorViewModel_MaxPage);
                return;
            }

            PageCount++;
            TotalAmount = (PageCount * GetPriceEachPaper()).ToString() + _currencySymbol;
        });

        [ObservableProperty]
        private bool _isDownloadingSample;

        /// <summary>
        /// Free sample PDF download/share: framed QR labels in the selected
        /// colour plus whole-label black-and-white barcode labels, clearly
        /// marked SAMPLE, for the selected A4/A5 page. Fully offline; no
        /// payment, subscription, backend, database or identity change, so
        /// existing users' data and labels are untouched.
        /// </summary>
        public AsyncRelayCommand DownloadFreeSampleCommand => new AsyncRelayCommand(async () =>
        {
            if (IsDownloadingSample) return;
            IsDownloadingSample = true;
            try
            {
                bool isA5 = !string.IsNullOrWhiteSpace(SelectedPage) && SelectedPage.Contains("A5");
                string pageType = isA5 ? "A5" : "A4";
                string qrColor = string.IsNullOrWhiteSpace(HexCode) ? "#000000" : HexCode;

                var qrCodes = await _codeGeneratorService.GenerateQrCodesAsync(
                    tag: "SAMPLE", noOfPage: 1, hexColor: qrColor, pageType: pageType);
                var barCodes = await _codeGeneratorService.GenerateBarcodesAsync(
                    tag: "SAMPLE", noOfPage: 1, pageType: pageType, hexColor: "#000000");

                byte[] pdf = await _pdfGeneratorService.GenerateSamplePdfAsync(
                    qrCodes, barCodes, pageType, qrColor);

                string filePath = Path.Combine(FileSystem.CacheDirectory,
                    $"QrSortable-Free-Sample-{pageType}.pdf");
                await File.WriteAllBytesAsync(filePath, pdf);

                await Share.Default.RequestAsync(new ShareFileRequest
                {
                    Title = AppResources.CodeGeneratorViewModel_FreeSampleText,
                    File = new ShareFile(filePath)
                });
            }
            catch (Exception)
            {
                await _toastService.DisplayToast(AppResources.CodeGeneratorViewModel_FreeSampleErrorText);
            }
            finally
            {
                IsDownloadingSample = false;
            }
        });

        // Website sync links (production routes only, so no 404).
        public AsyncRelayCommand OpenGuideCommand => new AsyncRelayCommand(async () =>
            await Browser.Default.OpenAsync(ReviewsService.GuideUrl));

        // In-app reviews display via public proxy (emails stripped).
        public System.Collections.ObjectModel.ObservableCollection<AppReview> Reviews { get; } = new();

        [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
        private bool _isLoadingReviews = false;

        public AsyncRelayCommand LoadReviewsCommand => new AsyncRelayCommand(async () =>
        {
            if (IsLoadingReviews) return;
            IsLoadingReviews = true;
            try
            {
                var reviews = await ReviewsService.FetchAsync();
                Reviews.Clear();
                foreach (var review in reviews.Take(20)) Reviews.Add(review);
            }
            finally { IsLoadingReviews = false; }
        });

        public AsyncRelayCommand OpenReviewsCommand => new AsyncRelayCommand(async () =>
            await Browser.Default.OpenAsync("https://www.qrsortable.com/app-feedback"));

        public AsyncRelayCommand BuyNowCommand => new AsyncRelayCommand(async () =>
        {

            if (string.IsNullOrWhiteSpace(SelectedCode))
            {
                await DialogService.ShowAlertDialog(AppResources.CodeGeneratorViewModel_MissingTitle,
                    AppResources.CodeGeneratorViewModel_SelectCode, AppResources.Dialog_OK_Text);
                return;
            }

            if (string.IsNullOrWhiteSpace(SelectedPage))
            {
                await DialogService.ShowAlertDialog(AppResources.CodeGeneratorViewModel_MissingTitle,
                    AppResources.CodeGeneratorViewModel_SelectPage, AppResources.Dialog_OK_Text);
                return;
            }

            _product.CodeType = SelectedCode;
            _product.PageType = SelectedPage;
            _product.TagName = TagName;
            _product.ColorHex = SelectedCode == AppResources.CodeGeneratorViewModel_BarcodeText ? "#000000" : HexCode;
            _product.NumberOfPages = PageCount;
            _product.TotalPrice = PageCount * GetPriceEachPaper();

            await NavigationService.Navigate<PaymentShipmentView>(_product);
        });

        private int GetPriceEachPaper()
        {
            if (SelectedPage.Contains("A5"))
                return _priceEachA5Paper;
            else
                return _priceEachA4Paper;

        }
    }
}