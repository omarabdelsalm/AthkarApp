using CommunityToolkit.Maui.Views;
using AthkarApp.Models;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Storage;

namespace AthkarApp.Views;

public partial class CreateKhatmahPopup : Popup
{
    private string _selectedColor = "#5EB670";
    private readonly bool _isEditMode;
    private readonly int _savedLastReadPage;
    private int _startPage = 1;
    private int _editCurrentPage = 1;
    private bool _startFromCurrentPage = true;

    private Label? PopupTitleLabelControl => this.FindByName<Label>("PopupTitleLabel");
    private Button? SubmitButtonControl => this.FindByName<Button>("SubmitButton");
    private Entry? KhatmahNameEntryControl => this.FindByName<Entry>("KhatmahNameEntry");
    private Slider? ScopeSliderControl => this.FindByName<Slider>("ScopeSlider");
    private Label? ScopeStartJuzLabelControl => this.FindByName<Label>("ScopeStartJuzLabel");
    private Label? DurationLabelControl => this.FindByName<Label>("DurationLabel");
    private Label? WirdLabelControl => this.FindByName<Label>("WirdLabel");
    private Label? ScopeValueLabelControl => this.FindByName<Label>("ScopeValueLabel");
    private Border? BlueBookmarkBorderControl => this.FindByName<Border>("BlueBookmarkBorder");
    private Border? OrangeBookmarkBorderControl => this.FindByName<Border>("OrangeBookmarkBorder");
    private Border? BrownBookmarkBorderControl => this.FindByName<Border>("BrownBookmarkBorder");
    private Border? RedBookmarkBorderControl => this.FindByName<Border>("RedBookmarkBorder");
    private Border? GreenBookmarkBorderControl => this.FindByName<Border>("GreenBookmarkBorder");
    private TimePicker? ReminderTimePickerControl => this.FindByName<TimePicker>("ReminderTimePicker");
    private Switch? ReminderSwitchControl => this.FindByName<Switch>("ReminderSwitch");
    private VerticalStackLayout? StartPointSectionControl => this.FindByName<VerticalStackLayout>("StartPointSection");
    private Border? StartCurrentBorderControl => this.FindByName<Border>("StartCurrentBorder");
    private Border? StartBeginningBorderControl => this.FindByName<Border>("StartBeginningBorder");
    private Label? StartCurrentLabelControl => this.FindByName<Label>("StartCurrentLabel");
    private Grid? EditCurrentPageSectionControl => this.FindByName<Grid>("EditCurrentPageSection");
    private Label? CurrentPageEditLabelControl => this.FindByName<Label>("CurrentPageEditLabel");
    private Border? Preset7BorderControl => this.FindByName<Border>("Preset7Border");
    private Border? Preset15BorderControl => this.FindByName<Border>("Preset15Border");
    private Border? Preset30BorderControl => this.FindByName<Border>("Preset30Border");
    private Border? Preset60BorderControl => this.FindByName<Border>("Preset60Border");

    public CreateKhatmahPopup(KhatmahPlanConfig? existingConfig = null, int? currentReadPage = null)
    {
        InitializeComponent();

        _isEditMode = existingConfig != null;
        _savedLastReadPage = Math.Clamp(currentReadPage ?? Preferences.Default.Get(KhatmahProgressHelper.LastReadPageKey, 1), 1, 604);
        _editCurrentPage = _savedLastReadPage;

        if (_isEditMode && existingConfig != null)
        {
            if (PopupTitleLabelControl != null) PopupTitleLabelControl.Text = "تعديل الختمة";
            if (SubmitButtonControl != null) SubmitButtonControl.Text = "حفظ التعديلات";
            if (StartPointSectionControl != null) StartPointSectionControl.IsVisible = false;
            if (EditCurrentPageSectionControl != null) EditCurrentPageSectionControl.IsVisible = true;
            if (CurrentPageEditLabelControl != null) CurrentPageEditLabelControl.Text = _editCurrentPage.ToString();

            _startPage = Math.Clamp(existingConfig.StartPage, 1, 604);
            _selectedColor = string.IsNullOrWhiteSpace(existingConfig.ColorHex) ? "#5EB670" : existingConfig.ColorHex;

            if (KhatmahNameEntryControl != null) KhatmahNameEntryControl.Text = existingConfig.Name;
            if (DurationLabelControl != null) DurationLabelControl.Text = Math.Max(1, existingConfig.DurationDays).ToString();
            if (ReminderTimePickerControl != null) ReminderTimePickerControl.Time = existingConfig.ReminderTime;
            if (ReminderSwitchControl != null) ReminderSwitchControl.IsToggled = existingConfig.ReminderEnabled;

            int endJuz = existingConfig.EndPage >= 604 ? 30 : Math.Clamp((existingConfig.EndPage - 1) / 20, 1, 30);
            int minJuz = GetJuzForPage(_startPage);
            if (ScopeSliderControl != null)
            {
                ScopeSliderControl.Minimum = minJuz;
                ScopeSliderControl.Value = Math.Max(minJuz, endJuz);
            }
            if (ScopeStartJuzLabelControl != null)
            {
                ScopeStartJuzLabelControl.Text = $"الجزء {minJuz}";
            }
        }
        else
        {
            SetDefaultHijriName();
            if (StartCurrentLabelControl != null)
            {
                StartCurrentLabelControl.Text = $"صفحتي الحالية (ص {_savedLastReadPage})";
            }

            // If user already read beyond page 1 (and not at the very end), default to keeping their spot
            _startFromCurrentPage = _savedLastReadPage > 1 && _savedLastReadPage < 604;
            ApplyStartPointSelection();
        }

        var scopeSlider = ScopeSliderControl;
        if (scopeSlider != null)
        {
            scopeSlider.ValueChanged += OnScopeSliderValueChanged;
        }

        UpdateScopeLabel();
        UpdateWirdAmount();
        UpdateColorSelectionUI();
        UpdateDurationPresetsUI();
    }

    private void SetDefaultHijriName()
    {
        try
        {
            var umAlQura = new System.Globalization.UmAlQuraCalendar();
            DateTime now = DateTime.Now;
            int hDay = umAlQura.GetDayOfMonth(now);
            int hMonth = umAlQura.GetMonth(now);

            string[] hijriMonths = {
                "محرم", "صفر", "ربيع الأول", "ربيع الآخر",
                "جمادى الأولى", "جمادى الآخرة", "رجب", "شعبان",
                "رمضان", "شوال", "ذو القعدة", "ذو الحجة"
            };

            string monthName = (hMonth >= 1 && hMonth <= 12) ? hijriMonths[hMonth - 1] : "";
            if (KhatmahNameEntryControl != null)
            {
                KhatmahNameEntryControl.Text = $"ختمتي - {hDay} {monthName}";
            }
        }
        catch
        {
            if (KhatmahNameEntryControl != null)
            {
                KhatmahNameEntryControl.Text = $"ختمتي - {DateTime.Now:dd-MM}";
            }
        }
    }

    private static int GetJuzForPage(int pageNumber)
    {
        if (pageNumber <= 21) return 1;
        if (pageNumber >= 582) return 30;
        return Math.Clamp((pageNumber - 2) / 20 + 1, 1, 30);
    }

    private void OnCloseClicked(object sender, EventArgs e)
    {
        Close(null);
    }

    private void OnStartOptionTapped(object sender, EventArgs e)
    {
        if (e is TappedEventArgs tapped && tapped.Parameter is string option)
        {
            _startFromCurrentPage = option == "current";
            ApplyStartPointSelection();
            UpdateScopeLabel();
            UpdateWirdAmount();
        }
    }

    private void ApplyStartPointSelection()
    {
        _startPage = _startFromCurrentPage ? _savedLastReadPage : 1;
        int minJuz = GetJuzForPage(_startPage);

        if (ScopeSliderControl != null)
        {
            ScopeSliderControl.Minimum = minJuz;
            if (ScopeSliderControl.Value < minJuz)
            {
                ScopeSliderControl.Value = 30;
            }
        }
        if (ScopeStartJuzLabelControl != null)
        {
            ScopeStartJuzLabelControl.Text = $"الجزء {minJuz}";
        }

        if (StartCurrentBorderControl != null && StartBeginningBorderControl != null)
        {
            StartCurrentBorderControl.BackgroundColor = _startFromCurrentPage ? Color.FromArgb("#E0F2E0") : Colors.White;
            StartCurrentBorderControl.Stroke = _startFromCurrentPage ? Color.FromArgb("#5EB670") : Color.FromArgb("#D5D5D5");
            StartCurrentBorderControl.StrokeThickness = _startFromCurrentPage ? 2 : 1;

            StartBeginningBorderControl.BackgroundColor = !_startFromCurrentPage ? Color.FromArgb("#E0F2E0") : Colors.White;
            StartBeginningBorderControl.Stroke = !_startFromCurrentPage ? Color.FromArgb("#5EB670") : Color.FromArgb("#D5D5D5");
            StartBeginningBorderControl.StrokeThickness = !_startFromCurrentPage ? 2 : 1;
        }
    }

    private void OnIncreaseCurrentPage(object sender, EventArgs e)
    {
        if (_editCurrentPage < 604)
        {
            _editCurrentPage++;
            if (CurrentPageEditLabelControl != null)
            {
                CurrentPageEditLabelControl.Text = _editCurrentPage.ToString();
            }
        }
    }

    private void OnDecreaseCurrentPage(object sender, EventArgs e)
    {
        if (_editCurrentPage > _startPage)
        {
            _editCurrentPage--;
            if (CurrentPageEditLabelControl != null)
            {
                CurrentPageEditLabelControl.Text = _editCurrentPage.ToString();
            }
        }
    }

    private void OnScopeSliderValueChanged(object? sender, ValueChangedEventArgs e)
    {
        UpdateScopeLabel();
        UpdateWirdAmount();
    }

    private void UpdateScopeLabel()
    {
        var scopeSlider = ScopeSliderControl;
        var scopeValueLabel = ScopeValueLabelControl;
        if (scopeSlider == null || scopeValueLabel == null) return;

        int selectedJuz = (int)Math.Round(scopeSlider.Value);
        int startJuz = GetJuzForPage(_startPage);

        if (startJuz == 1 && selectedJuz == 30)
        {
            scopeValueLabel.Text = "كامل المصحف (30 جزء)";
        }
        else if (startJuz == selectedJuz)
        {
            scopeValueLabel.Text = $"الجزء {selectedJuz}";
        }
        else
        {
            scopeValueLabel.Text = $"من الجزء {startJuz} إلى {selectedJuz}";
        }
    }

    private void OnIncreaseDays(object sender, EventArgs e)
    {
        var durationLabel = DurationLabelControl;
        if (durationLabel != null && int.TryParse(durationLabel.Text, out int days))
        {
            days++;
            durationLabel.Text = days.ToString();
            UpdateDurationPresetsUI();
            UpdateWirdAmount();
        }
    }

    private void OnDecreaseDays(object sender, EventArgs e)
    {
        var durationLabel = DurationLabelControl;
        if (durationLabel != null && int.TryParse(durationLabel.Text, out int days) && days > 1)
        {
            days--;
            durationLabel.Text = days.ToString();
            UpdateDurationPresetsUI();
            UpdateWirdAmount();
        }
    }

    private void OnDurationPresetTapped(object sender, EventArgs e)
    {
        if (e is TappedEventArgs tapped && tapped.Parameter is string presetStr && int.TryParse(presetStr, out int days))
        {
            if (DurationLabelControl != null)
            {
                DurationLabelControl.Text = days.ToString();
            }
            UpdateDurationPresetsUI();
            UpdateWirdAmount();
        }
    }

    private void UpdateDurationPresetsUI()
    {
        if (DurationLabelControl == null || !int.TryParse(DurationLabelControl.Text, out int days))
            days = 30;

        SetPresetStyle(Preset7BorderControl, days == 7);
        SetPresetStyle(Preset15BorderControl, days == 15);
        SetPresetStyle(Preset30BorderControl, days == 30);
        SetPresetStyle(Preset60BorderControl, days == 60);
    }

    private static void SetPresetStyle(Border? border, bool isSelected)
    {
        if (border == null) return;
        border.BackgroundColor = isSelected ? Color.FromArgb("#E0F2E0") : Colors.White;
        border.Stroke = isSelected ? Color.FromArgb("#5EB670") : Color.FromArgb("#D5D5D5");
        border.StrokeThickness = isSelected ? 2 : 1;
    }

    private void UpdateWirdAmount()
    {
        var wirdLabel = WirdLabelControl;
        var durationLabel = DurationLabelControl;
        var scopeSlider = ScopeSliderControl;

        if (wirdLabel == null || durationLabel == null || scopeSlider == null)
            return;

        if (!int.TryParse(durationLabel.Text, out int days) || days < 1)
            days = 30;

        int selectedJuz = (int)Math.Round(scopeSlider.Value);
        int endPage = selectedJuz >= 30 ? 604 : Math.Clamp(selectedJuz * 20 + 1, _startPage, 604);
        int totalPages = Math.Max(1, endPage - _startPage + 1);

        double pagesPerDay = (double)totalPages / days;
        double juzPerDay = pagesPerDay / 20.0;

        if (juzPerDay >= 0.95)
        {
            double roundedJuz = Math.Round(juzPerDay, 1);
            wirdLabel.Text = $"{roundedJuz} جزء";
        }
        else
        {
            int roundedPages = Math.Max(1, (int)Math.Ceiling(pagesPerDay));
            wirdLabel.Text = $"{roundedPages} صفحة";
        }
    }

    private void OnColorTapped(object sender, EventArgs e)
    {
        if (e is TappedEventArgs tappedEventArgs && tappedEventArgs.Parameter is string colorHex)
        {
            _selectedColor = colorHex;
            UpdateColorSelectionUI();
        }
    }

    private void UpdateColorSelectionUI()
    {
        var map = new (Border? Border, string Hex, string SelectedBg)[]
        {
            (BlueBookmarkBorderControl, "#3498db", "#E3F2FD"),
            (OrangeBookmarkBorderControl, "#e67e22", "#FFF3E0"),
            (BrownBookmarkBorderControl, "#8d6e63", "#EFEBE9"),
            (RedBookmarkBorderControl, "#e74c3c", "#FFEBEE"),
            (GreenBookmarkBorderControl, "#5EB670", "#E0F2E0")
        };

        foreach (var item in map)
        {
            if (item.Border == null) continue;
            bool isSelected = _selectedColor == item.Hex;
            item.Border.BackgroundColor = isSelected ? Color.FromArgb(item.SelectedBg) : Colors.Transparent;
            item.Border.StrokeThickness = isSelected ? 4 : 2;
        }
    }

    private void OnCreateClicked(object sender, EventArgs e)
    {
        var durationLabel = DurationLabelControl;
        var scopeSlider = ScopeSliderControl;
        var khatmahNameEntry = KhatmahNameEntryControl;
        var reminderSwitch = ReminderSwitchControl;
        var reminderTimePicker = ReminderTimePickerControl;

        if (!int.TryParse(durationLabel?.Text, out int days) || days < 1)
            days = 30;

        int selectedJuz = scopeSlider != null ? (int)Math.Round(scopeSlider.Value) : 30;
        int endPage = selectedJuz >= 30 ? 604 : Math.Clamp(selectedJuz * 20 + 1, _startPage, 604);

        var config = new KhatmahPlanConfig
        {
            Name = string.IsNullOrWhiteSpace(khatmahNameEntry?.Text) ? "ختمتي" : khatmahNameEntry.Text.Trim(),
            DurationDays = days,
            StartPage = _startPage,
            EndPage = endPage,
            ColorHex = _selectedColor,
            ReminderEnabled = reminderSwitch?.IsToggled ?? true,
            ReminderTime = reminderTimePicker?.Time ?? TimeSpan.FromHours(21),
            UpdatedCurrentPage = _isEditMode ? _editCurrentPage : (_startFromCurrentPage ? _savedLastReadPage : 1)
        };

        Close(config);
    }
}
