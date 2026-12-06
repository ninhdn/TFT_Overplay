using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TftOverlay.Core.Models;
using TftOverlay.Core.Services;

namespace TftOverlay.App.Views;

public partial class CompEditorWindow : Window
{
    private readonly StaticCatalog _catalog;
    private readonly MetaComp? _editing;
    private readonly HashSet<string> _selectedChamps = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _carryItems = [];
    private readonly Dictionary<string, ToggleButton> _champButtons = new(StringComparer.OrdinalIgnoreCase);

    public MetaComp? ResultComp { get; private set; }

    public CompEditorWindow(StaticCatalog catalog, IconCacheService? _, MetaComp? existing)
    {
        InitializeComponent();
        _catalog = catalog;
        _editing = existing;

        TierCombo.ItemsSource = new[] { "S", "A", "B", "C" };
        PlaystyleCombo.ItemsSource = new[] { "Fast 8", "Reroll", "Fast 9" };

        var items = _catalog.CompletedItems.OrderBy(i => i.Name).ToList();
        ItemPickerCombo.ItemsSource = items;
        ItemPickerCombo.DisplayMemberPath = "Name";

        BuildChampionCheckChips();

        if (existing != null)
        {
            NameBox.Text = existing.Name;
            TierCombo.SelectedItem = existing.Tier;
            PlaystyleCombo.SelectedItem = existing.Playstyle;
            TeamCodeBox.Text = existing.TeamPlannerCode;
            LevelingBox.Text = existing.LevelingGuide;
            NotesBox.Text = existing.Notes;

            foreach (var u in existing.Units)
            {
                _selectedChamps.Add(u.ChampionApiName);
                if (_champButtons.TryGetValue(u.ChampionApiName, out var tb))
                {
                    tb.IsChecked = true;
                }
                if (u.IsCarry)
                {
                    _carryItems.AddRange(u.RecommendedItems.Take(3));
                }
            }

            RefreshCarryDropdown(existing.Units.FirstOrDefault(u => u.IsCarry)?.ChampionApiName);
            RefreshCarryItemsStrip();
        }
        else
        {
            TierCombo.SelectedItem = "S";
            PlaystyleCombo.SelectedItem = "Fast 8";
            LevelingBox.Text = "2-1 lên 4, 3-2 lên 6, 4-2 lên 8 roll khung bài.";
        }
    }

    private void BuildChampionCheckChips()
    {
        ChampsSelectPanel.Children.Clear();
        _champButtons.Clear();

        foreach (var ch in _catalog.Champions.OrderBy(c => c.Cost).ThenBy(c => c.Name))
        {
            var tb = new ToggleButton
            {
                Style = (Style)FindResource("FilterToggleStyle"),
                Content = $"{ch.Name} ({ch.Cost}g)",
                Tag = ch.ApiName,
                Margin = new Thickness(0, 0, 4, 4),
                Padding = new Thickness(6, 3, 6, 3),
                FontSize = 11
            };

            tb.Checked += (_, _) =>
            {
                if (_selectedChamps.Count >= 10)
                {
                    tb.IsChecked = false;
                    return;
                }
                _selectedChamps.Add(ch.ApiName);
                RefreshCarryDropdown(CarryCombo.SelectedValue as string);
            };

            tb.Unchecked += (_, _) =>
            {
                _selectedChamps.Remove(ch.ApiName);
                RefreshCarryDropdown(CarryCombo.SelectedValue as string);
            };

            _champButtons[ch.ApiName] = tb;
            ChampsSelectPanel.Children.Add(tb);
        }
    }

    private void RefreshCarryDropdown(string? preferredCarryApi)
    {
        var chosen = _catalog.Champions
            .Where(c => _selectedChamps.Contains(c.ApiName))
            .OrderByDescending(c => c.Cost)
            .ToList();

        CarryCombo.ItemsSource = chosen;
        CarryCombo.DisplayMemberPath = "Name";
        CarryCombo.SelectedValuePath = "ApiName";

        if (!string.IsNullOrWhiteSpace(preferredCarryApi) &&
            chosen.Any(c => c.ApiName.Equals(preferredCarryApi, StringComparison.OrdinalIgnoreCase)))
        {
            CarryCombo.SelectedValue = preferredCarryApi;
        }
        else if (chosen.Count > 0)
        {
            CarryCombo.SelectedIndex = 0;
        }
    }

    private void RefreshCarryItemsStrip()
    {
        SelectedCarryItemsPanel.Children.Clear();
        var byApi = _catalog.CompletedItems.ToDictionary(i => i.ApiName, i => i, StringComparer.OrdinalIgnoreCase);

        foreach (var api in _carryItems.ToList())
        {
            var name = byApi.TryGetValue(api, out var info) ? info.Name : api;
            var btn = new Button
            {
                Content = $"{name} ✕",
                Style = (Style)FindResource("FlatButtonStyle"),
                FontSize = 10.5,
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(0, 0, 4, 4)
            };
            btn.Click += (_, _) =>
            {
                _carryItems.Remove(api);
                RefreshCarryItemsStrip();
            };
            SelectedCarryItemsPanel.Children.Add(btn);
        }
    }

    private void ItemPickerCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ItemPickerCombo.SelectedItem is ItemInfo info)
        {
            if (_carryItems.Count < 3 && !_carryItems.Contains(info.ApiName, StringComparer.OrdinalIgnoreCase))
            {
                _carryItems.Add(info.ApiName);
                RefreshCarryItemsStrip();
            }
            ItemPickerCombo.SelectedIndex = -1;
        }
    }

    private void DecodeCodeBtn_Click(object sender, RoutedEventArgs e)
    {
        ValidationErrorText.Text = string.Empty;
        if (!TeamPlannerCodeService.TryDecode(TeamCodeBox.Text, _catalog, out var champs, out _, out var err))
        {
            ValidationErrorText.Text = err;
            return;
        }

        _selectedChamps.Clear();
        foreach (var tb in _champButtons.Values) tb.IsChecked = false;

        foreach (var ch in champs)
        {
            _selectedChamps.Add(ch.ApiName);
            if (_champButtons.TryGetValue(ch.ApiName, out var tb))
            {
                tb.IsChecked = true;
            }
        }

        RefreshCarryDropdown(null);
        if (string.IsNullOrWhiteSpace(NameBox.Text) && champs.Count > 0)
        {
            var top = champs.OrderByDescending(c => c.Cost).First();
            NameBox.Text = $"Bài tủ {top.Name}";
        }
    }

    private void SaveBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            ValidationErrorText.Text = "Vui lòng nhập tên bài tủ.";
            return;
        }

        if (_selectedChamps.Count == 0)
        {
            ValidationErrorText.Text = "Vui lòng chọn ít nhất 1 tướng hoặc giải mã Team Planner Code.";
            return;
        }

        var champByApi = _catalog.Champions.ToDictionary(c => c.ApiName, c => c, StringComparer.OrdinalIgnoreCase);
        var carryApi = CarryCombo.SelectedValue as string;
        var playstyle = PlaystyleCombo.SelectedItem as string ?? "Fast 8";

        var units = _selectedChamps.Select(api =>
        {
            var isCarry = string.Equals(api, carryApi, StringComparison.OrdinalIgnoreCase);
            var cost = champByApi.TryGetValue(api, out var ch) ? ch.Cost : 2;
            return new CompUnit
            {
                ChampionApiName = api,
                TargetStars = (playstyle == "Reroll" && cost <= 3 && isCarry) ? 3 : 2,
                IsCarry = isCarry,
                IsTank = false,
                RecommendedItems = isCarry ? [.. _carryItems] : []
            };
        }).ToList();

        MetaClusteringService.AssignDefaultHexPositions(units, champByApi);

        ResultComp = new MetaComp
        {
            Id = _editing?.Id ?? $"custom-{Guid.NewGuid():N}"[..16],
            Name = NameBox.Text.Trim(),
            Tier = TierCombo.SelectedItem as string ?? "A",
            Playstyle = playstyle,
            AvgPlacement = _editing?.AvgPlacement > 0 ? _editing.AvgPlacement : 4.10,
            Top4Rate = _editing?.Top4Rate > 0 ? _editing.Top4Rate : 56.0,
            WinRate = _editing?.WinRate > 0 ? _editing.WinRate : 14.0,
            PickRate = _editing?.PickRate ?? 0,
            SampleCount = _editing?.SampleCount ?? 0,
            Units = units,
            ActiveTraits = MetaClusteringService.ComputeActiveTraits(units, _catalog),
            LevelingGuide = LevelingBox.Text.Trim(),
            TeamPlannerCode = TeamPlannerCodeService.Encode(units, _catalog),
            Notes = NotesBox.Text.Trim(),
            IsCustom = true,
            IsPinned = _editing?.IsPinned ?? true
        };

        DialogResult = true;
        Close();
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
