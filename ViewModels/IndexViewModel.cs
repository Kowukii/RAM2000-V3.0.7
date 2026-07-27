using Prism.Commands;
using Prism.Mvvm;
using Prism.Regions;
using RAM100_PRISM_2.Services;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Text;
using System.Windows.Input;

namespace RAM100_PRISM_2.ViewModels
{
    public class IndexViewModel : BindableBase
    {
        private readonly IRegionManager _regionManager;
        private readonly ILanguageService _languageService;
        IRegionNavigationJournal journal;

        private bool _isLoading;
        public bool IsLoading
        {
            get => _isLoading;
            set => SetProperty(ref _isLoading, value);
        }

        // 多语言文本属性
        private string _manualOperationText;
        public string ManualOperationText
        {
            get => _manualOperationText;
            set => SetProperty(ref _manualOperationText, value);
        }

        private string _autoOperationText;
        public string AutoOperationText
        {
            get => _autoOperationText;
            set => SetProperty(ref _autoOperationText, value);
        }

        private string _recipeOperationText;
        public string RecipeOperationText
        {
            get => _recipeOperationText;
            set => SetProperty(ref _recipeOperationText, value);
        }

        private string _alarmInfoText;
        public string AlarmInfoText
        {
            get => _alarmInfoText;
            set => SetProperty(ref _alarmInfoText, value);
        }

        private string _helpDocText;
        public string HelpDocText
        {
            get => _helpDocText;
            set => SetProperty(ref _helpDocText, value);
        }

        private string _recipeManagementText;
        public string RecipeManagementText
        {
            get => _recipeManagementText;
            set => SetProperty(ref _recipeManagementText, value);
        }

        private string _dataQueryText;
        public string DataQueryText
        {
            get => _dataQueryText;
            set => SetProperty(ref _dataQueryText, value);
        }

        private string _feedingAssistantText;
        public string FeedingAssistantText
        {
            get => _feedingAssistantText;
            set => SetProperty(ref _feedingAssistantText, value);
        }

        private string _productNameText;
        public string ProductNameText
        {
            get => _productNameText;
            set => SetProperty(ref _productNameText, value);
        }

        private string _productModelText;
        public string ProductModelText
        {
            get => _productModelText;
            set => SetProperty(ref _productModelText, value);
        }

        private string _loadingText;
        public string LoadingText
        {
            get => _loadingText;
            set => SetProperty(ref _loadingText, value);
        }

        public IndexViewModel(IRegionManager regionManager, ILanguageService languageService)
        {


            _regionManager = regionManager;
            _languageService = languageService;

            // 订阅语言变更事件
            _languageService.LanguageChanged += (s, e) => UpdateLanguageTexts();

            // 初始化文本
            UpdateLanguageTexts();


            NavigateToMonitorCommand = new DelegateCommand(NavigateToMonitor);
            NavigateToRecordCommand = new DelegateCommand(NavigateToRecord);
            NavigateToSettingsCommand = new DelegateCommand(NavigateToSettings);
            NavigateToAlarmCommand = new DelegateCommand(NavigateToAlarm);
            NavigateToHelpCommand = new DelegateCommand(NavigateToHelp);
            NavigateToUserCommand = new DelegateCommand(NavigateToUser);
            NavigateToLogCommand = new DelegateCommand(NavigateToLog);
            NavigateToAboutCommand = new DelegateCommand(NavigateToAbout);

            NavigateToSplitViewCommand = new DelegateCommand<string>(OnNavigateToSplitView);
            SwitchLanguageCommand = new DelegateCommand(() => _languageService.ToggleLanguage());

        }

        // 多语言文本更新方法
        private void UpdateLanguageTexts()
        {
            ManualOperationText = _languageService.Translate("ManualOperation");
            AutoOperationText = _languageService.Translate("AutoOperation");
            RecipeOperationText = _languageService.Translate("RecipeOperation");
            AlarmInfoText = _languageService.Translate("AlarmInfo");
            HelpDocText = _languageService.Translate("HelpDoc");
            RecipeManagementText = _languageService.Translate("RecipeManagement");
            DataQueryText = _languageService.Translate("DataQuery");
            FeedingAssistantText = _languageService.Translate("FeedingAssistant");
            ProductNameText = _languageService.Translate("ProductName");
            ProductModelText = _languageService.Translate("ProductModel");
            LoadingText = _languageService.Translate("Loading");
        }

        public DelegateCommand<string> NavigateToSplitViewCommand { get; private set; }
        public DelegateCommand SwitchLanguageCommand { get; private set; }

        public ICommand NavigateToMonitorCommand { get; }
        public ICommand NavigateToRecordCommand { get; }
        public ICommand NavigateToSettingsCommand { get; }
        public ICommand NavigateToAlarmCommand { get; }
        public ICommand NavigateToHelpCommand { get; }
        public ICommand NavigateToUserCommand { get; }
        public ICommand NavigateToLogCommand { get; }
        public ICommand NavigateToAboutCommand { get; }

     
      
     

        private void OnNavigateToSplitView(string viewType)
        {
            IsLoading = true;
            string navigationTarget = "PageSM";

            switch (viewType)
            {
                case "Scenario1":
                    navigationTarget = "PageSM?LeftView=PageAcc&RightView=PageMRW";
                    break;
                case "Scenario2":
                    navigationTarget = "PageSM?LeftView=PageAcc&RightView=PageARW";
                    break;
                case "Scenario3":
                    navigationTarget = "PageSM?LeftView=PageAcc&RightView=PageAC";
                    break;
                default:
                    navigationTarget = "PageSM?LeftView=PageAcc&RightView=PageMRW";
                    break;
            }

            try
            {
                _regionManager.RequestNavigate("ContentRegion", navigationTarget, (result) =>
                {
                    IsLoading = false;
                });
            }
            catch (Exception)
            {
                IsLoading = false;
            }
        }

        private void NavigateToMonitor()
        {
            IsLoading = true;
            //_regionManager.RequestNavigate("ContentRegion", "PageMC");
            _regionManager.RequestNavigate("ContentRegion", "PageMC", arg =>
            {
                journal = arg.Context.NavigationService.Journal;
                IsLoading = false;
            });
        }

        private void NavigateToRecord()
        {
            IsLoading = true;
            //_regionManager.RequestNavigate("ContentRegion", "PageAC");
            _regionManager.RequestNavigate("ContentRegion", "PageAC", arg =>
            {
                journal = arg.Context.NavigationService.Journal;
                IsLoading = false;
            });
        }

        private void NavigateToSettings()
        {
            IsLoading = true;
            //_regionManager.RequestNavigate("ContentRegion", "PagePM");
            _regionManager.RequestNavigate("ContentRegion", "PagePM", arg =>
            {
                journal = arg.Context.NavigationService.Journal;
                IsLoading = false;
            });
        }

        private void NavigateToAlarm()
        {
            IsLoading = true;
            _regionManager.RequestNavigate("ContentRegion", "PageLA", arg =>
            {
                IsLoading = false;
            });
        }

        private void NavigateToHelp()
        {
            IsLoading = true;
            _regionManager.RequestNavigate("ContentRegion", "PageDirection", arg =>
            {
                IsLoading = false;
            });
        }

        private void NavigateToUser()
        {
            IsLoading = true;
            _regionManager.RequestNavigate("ContentRegion", "PageNI", arg =>
            {
                IsLoading = false;
            });
        }

        private void NavigateToLog()
        {
            IsLoading = true;
            _regionManager.RequestNavigate("ContentRegion", "Pagedb", arg =>
            {
                IsLoading = false;
            });
        }

        private void NavigateToAbout()
        {
            IsLoading = true;
            _regionManager.RequestNavigate("ContentRegion", "PageTool", arg =>
            {
                IsLoading = false;
            });
        }
    }
}