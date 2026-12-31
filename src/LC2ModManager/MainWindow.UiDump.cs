using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LC2ModManager.Dialogs;
using LC2ModManager.Models;
using LC2ModManager.Services;

namespace LC2ModManager;

public partial class MainWindow
{
    private const double DumpDpi = 144.0; // 1.5x scale (1240x780 -> 1860x1170)

    private async Task RunSilentUiDumpAsync(string outputDir)
    {
        int exitCode = 0;
        var origLang = _settings.UiLanguage;
        var origTranslate = _settings.TranslateDescriptions;

        try
        {
            Directory.CreateDirectory(outputDir);
            var errorFile = Path.Combine(outputDir, "_dump_error.txt");
            if (File.Exists(errorFile))
            {
                try { File.Delete(errorFile); } catch { }
            }

            // Force initial layout before any captures
            await WaitForRenderAsync(120);

            // Load catalog/updates quietly in read-only mode (SettingsService._readOnly = true)
            await RunFullUpdateCheckAsync(isScheduled: false, silent: true);
            await WaitForRenderAsync(1200);

            // Ensure starting language is Simplified Chinese in memory (no disk write)
            if (LocalizationService.IsEnglish)
            {
                ApplySelectedLanguage("zh-CN");
                await WaitForRenderAsync(180);
            }

            // 1. Installed Mods default view
            NavInstalled.IsChecked = true;
            await WaitForRenderAsync(260);
            CaptureRootPng(Path.Combine(outputDir, "01_installed.png"));

            // 2. Installed Mods + right detail drawer
            var detailTarget = _installedCards.FirstOrDefault(c =>
                c.Name.Contains("ModSettings", StringComparison.OrdinalIgnoreCase)) ?? _installedCards.FirstOrDefault();
            if (detailTarget != null)
            {
                OpenDetailDrawerForInstalled(detailTarget);
                await WaitForRenderAsync(1200);
                CaptureRootPng(Path.Combine(outputDir, "02_installed_detail_drawer.png"));
                CloseDetailDrawer();
                await WaitForRenderAsync(120);
            }
            else
            {
                CaptureRootPng(Path.Combine(outputDir, "02_installed_detail_drawer.png"));
            }

            // 12. Launch split dropdown (Mod mode)
            await WaitForRenderAsync(100);
            if (LaunchModePopup.Child is FrameworkElement modPopupChild)
            {
                CaptureRootWithPopupPng(modPopupChild, LaunchSplitHost, Path.Combine(outputDir, "12_launch_dropdown.png"));
            }

            // 11. Compatibility Check modal dialog (read-only callbacks)
            var compatReport = CompatibilityCheckService.Analyze(_settings.GameDirectory, _settings, _onlineCatalog);
            var compatDlg = new CompatibilityDialog(
                compatReport,
                () => compatReport,
                _ => false,
                () => _installedCards);
            await CaptureRootWithDialogPngAsync(compatDlg, Path.Combine(outputDir, "11_compatibility_dialog.png"));

            // 16. Export Preset Share Code modal dialog
            if (_activePreset != null)
            {
                var presetCopy = new ModPreset
                {
                    Id = _activePreset.Id,
                    Name = _activePreset.Name,
                    EnabledPluginKeys = new List<string>(_activePreset.EnabledPluginKeys)
                };
                PluginManagerService.CapturePresetFromPlugins(_settings.GameDirectory, presetCopy);
                var shareCode = PresetShareService.ExportToShareCode(presetCopy, _settings, _settings.GameDirectory);
                var json = PresetShareService.ExportToJson(presetCopy, _settings, _settings.GameDirectory);
                int enabledCount = _installedCards.Count(c => c.Enabled);
                if (enabledCount == 0) enabledCount = presetCopy.EnabledPluginKeys.Count;

                var shareDlg = new ShareCodeDialog(
                    LocalizationService.T("导出方案分享码", "Export Profile Share Code"),
                    LocalizationService.T(
                        $"当前方案「{presetCopy.Name}」（含 {enabledCount} 个模组）已生成分享码，可复制发给好友或保存为 JSON 文件：",
                        $"Share code generated for \"{presetCopy.Name}\" ({enabledCount} mods). Copy it or save as JSON:"),
                    isExport: true,
                    initialText: shareCode,
                    jsonContent: json);
                await CaptureRootWithDialogPngAsync(shareDlg, Path.Combine(outputDir, "16_share_preset_dialog.png"));
            }

            // 17. Add GitHub Repository modal dialog
            var addGhDlg = new InputDialog(
                LocalizationService.T("从 GitHub Release 安装 Mod", "Install Mod from GitHub Release"),
                LocalizationService.T("输入或粘贴 GitHub 仓库地址：", "Enter or paste a GitHub repository:"),
                defaultValue: "",
                placeholder: LocalizationService.T("owner/repo 或 https://github.com/owner/repo", "owner/repo or https://github.com/owner/repo"),
                confirmText: LocalizationService.T("解析并安装", "Resolve & Install"));
            await CaptureRootWithDialogPngAsync(addGhDlg, Path.Combine(outputDir, "17_add_github_dialog.png"));

            // 22 & 23. Vanilla mode sidebar & dropdown preview (in-memory only, never touches doorstop_config.ini)
            _isVanillaModeActive = true;
            SidebarModeDot.Fill = DotVanillaBrush;
            ModeStatusText.Text = LocalizationService.T("纯净原版 · 停用所有模组", "Vanilla · Mods disabled");
            ModeStatusText.Foreground = (Brush)FindResource("AccentGreenBrush");
            UpdateLaunchSplitVisuals();
            await WaitForRenderAsync(120);
            CaptureRootPng(Path.Combine(outputDir, "22_vanilla_mode_sidebar.png"));
            if (LaunchModePopup.Child is FrameworkElement vanillaPopupChild)
            {
                CaptureRootWithPopupPng(vanillaPopupChild, LaunchSplitHost, Path.Combine(outputDir, "23_vanilla_launch_dropdown.png"));
            }
            RefreshStatusBadges();
            await WaitForRenderAsync(80);

            // 3. Online Store (All)
            NavOnline.IsChecked = true;
            ResetOnlineFilters_Click(this, new RoutedEventArgs());
            await WaitForRenderAsync(900);
            CaptureRootPng(Path.Combine(outputDir, "03_online_store.png"));

            // 8. Online Store (GitHub Only)
            OnlineSourceCombo.SelectedIndex = 2;
            await WaitForRenderAsync(600);
            CaptureRootPng(Path.Combine(outputDir, "08_online_store_github.png"));

            // 18. Online Store empty state
            OnlineSearchBox.Text = "__nonexistent_mod_query__";
            await WaitForRenderAsync(200);
            CaptureRootPng(Path.Combine(outputDir, "18_online_empty_state.png"));
            ResetOnlineFilters_Click(this, new RoutedEventArgs());
            await WaitForRenderAsync(120);

            // 4. Config Editor
            NavConfig.IsChecked = true;
            await WaitForRenderAsync(350);
            CaptureRootPng(Path.Combine(outputDir, "04_config_editor.png"));

            // 9. Config Editor dirty state (in-memory only, never calls CfgParser.Save)
            CfgEntry? mutatedEntry = null;
            string? originalValue = null;
            if (_activeCfg != null)
            {
                var allEntries = _activeCfg.Sections.SelectMany(s => s.Entries).ToList();
                mutatedEntry = allEntries.FirstOrDefault(en =>
                    string.Equals(en.Value, "true", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(en.Value, "false", StringComparison.OrdinalIgnoreCase))
                    ?? allEntries.FirstOrDefault();
                if (mutatedEntry != null)
                {
                    originalValue = mutatedEntry.Value;
                    if (string.Equals(originalValue, "true", StringComparison.OrdinalIgnoreCase))
                        mutatedEntry.Value = "false";
                    else if (string.Equals(originalValue, "false", StringComparison.OrdinalIgnoreCase))
                        mutatedEntry.Value = "true";
                    else
                        mutatedEntry.Value = originalValue + "_preview";

                    RecomputeActiveCfgDirty();
                    RenderActiveCfg();
                }
            }
            await WaitForRenderAsync(220);
            CaptureRootPng(Path.Combine(outputDir, "09_config_editor_dirty.png"));
            if (mutatedEntry != null && originalValue != null)
            {
                mutatedEntry.Value = originalValue;
                MarkCfgDirty(false);
                RenderActiveCfg();
                await WaitForRenderAsync(100);
            }

            // 5. Log Viewer
            NavLogs.IsChecked = true;
            await WaitForRenderAsync(260);
            CaptureRootPng(Path.Combine(outputDir, "05_logs.png"));

            // 6, 10, 13, 14, 15. Settings tabs
            NavSettings.IsChecked = true;
            SettingsTabGeneral.IsChecked = true;
            await WaitForRenderAsync(220);
            CaptureRootPng(Path.Combine(outputDir, "06_settings.png"));

            SettingsTabGame.IsChecked = true;
            await WaitForRenderAsync(220);
            CaptureRootPng(Path.Combine(outputDir, "10_settings_game_tab.png"));

            SettingsTabDownloads.IsChecked = true;
            await WaitForRenderAsync(220);
            CaptureRootPng(Path.Combine(outputDir, "13_settings_downloads_tab.png"));

            SettingsTabData.IsChecked = true;
            await WaitForRenderAsync(220);
            CaptureRootPng(Path.Combine(outputDir, "14_settings_data_tab.png"));

            SettingsTabAbout.IsChecked = true;
            await WaitForRenderAsync(220);
            CaptureRootPng(Path.Combine(outputDir, "15_settings_about_tab.png"));

            // 7. Help page
            NavHelp.IsChecked = true;
            await WaitForRenderAsync(220);
            CaptureRootPng(Path.Combine(outputDir, "07_help.png"));

            // 19, 20, 21. English UI spot-check (in-memory only, SettingsService is read-only)
            ApplySelectedLanguage("en-US");
            await WaitForRenderAsync(200);

            NavInstalled.IsChecked = true;
            await WaitForRenderAsync(260);
            CaptureRootPng(Path.Combine(outputDir, "19_en_installed.png"));

            NavOnline.IsChecked = true;
            await WaitForRenderAsync(320);
            CaptureRootPng(Path.Combine(outputDir, "20_en_online_store.png"));

            NavSettings.IsChecked = true;
            SettingsTabDownloads.IsChecked = true;
            await WaitForRenderAsync(240);
            CaptureRootPng(Path.Combine(outputDir, "21_en_settings_downloads.png"));

            // Restore original language settings in memory
            _settings.UiLanguage = origLang;
            _settings.TranslateDescriptions = origTranslate;
            LocalizationService.SetLanguage(origLang);
        }
        catch (Exception ex)
        {
            exitCode = 1;
            try
            {
                Directory.CreateDirectory(outputDir);
                File.WriteAllText(Path.Combine(outputDir, "_dump_error.txt"), ex.ToString());
            }
            catch { }
        }
        finally
        {
            Application.Current.Shutdown(exitCode);
        }
    }

    private async Task WaitForRenderAsync(int delayMs = 80)
    {
        UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.Render);
        if (delayMs > 0)
        {
            await Task.Delay(delayMs);
        }
        UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.Background);
    }

    private FrameworkElement GetRootElement() =>
        (FrameworkElement)Content;

    private static void SaveVisualToPng(Visual visual, double logicalWidth, double logicalHeight, string outputPath)
    {
        double scale = DumpDpi / 96.0;
        int pxW = Math.Max(1, (int)Math.Round(logicalWidth * scale));
        int pxH = Math.Max(1, (int)Math.Round(logicalHeight * scale));
        var rtb = new RenderTargetBitmap(pxW, pxH, DumpDpi, DumpDpi, PixelFormats.Pbgra32);
        rtb.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        encoder.Save(fs);
    }

    private void CaptureRootPng(string outputPath)
    {
        var root = GetRootElement();
        double w = root.ActualWidth > 0 ? root.ActualWidth : Width;
        double h = root.ActualHeight > 0 ? root.ActualHeight : Height;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Background ?? Brushes.Black, null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None }, null, new Rect(0, 0, w, h));
        }
        SaveVisualToPng(dv, w, h, outputPath);
    }

    private void CaptureRootWithPopupPng(FrameworkElement popupChild, FrameworkElement anchorTarget, string outputPath)
    {
        var root = GetRootElement();
        double rootW = root.ActualWidth > 0 ? root.ActualWidth : Width;
        double rootH = root.ActualHeight > 0 ? root.ActualHeight : Height;

        popupChild.InvalidateMeasure();
        popupChild.InvalidateArrange();
        popupChild.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var popupSize = popupChild.DesiredSize;
        double popW = Math.Max(popupSize.Width, popupChild.Width > 0 ? popupChild.Width : 0);
        double popH = popupSize.Height;
        popupChild.Arrange(new Rect(0, 0, popW, popH));
        popupChild.UpdateLayout();

        // Re-measure after layout in case wrapped TextBlocks expanded vertically
        if (popupChild.DesiredSize.Height > popH)
        {
            popH = popupChild.DesiredSize.Height;
            popupChild.Arrange(new Rect(0, 0, popW, popH));
            popupChild.UpdateLayout();
        }
        if (popupChild.ActualHeight > popH) popH = popupChild.ActualHeight;
        if (popupChild.ActualWidth > popW) popW = popupChild.ActualWidth;

        var anchor = anchorTarget.TransformToVisual(root).Transform(new Point(0, anchorTarget.ActualHeight));

        double topMargin = popupChild.Margin.Top;
        double drawX = Math.Clamp(anchor.X, 4, Math.Max(4, rootW - popW - 4));
        double drawY = Math.Clamp(anchor.Y, 4, Math.Max(4, rootH - popH - 4));

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Background ?? Brushes.Black, null, new Rect(0, 0, rootW, rootH));
            dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None }, null, new Rect(0, 0, rootW, rootH));

            // Draw soft drop shadow for popup card (aligned below top margin)
            var cardRect = new Rect(drawX, drawY + topMargin, popW, Math.Max(0, popH - topMargin));
            DrawSoftShadow(dc, cardRect, cornerRadius: 8);

            // Composite popup visual directly (zero Win32 activation)
            dc.DrawRectangle(
                new VisualBrush(popupChild)
                {
                    Stretch = Stretch.None,
                    AlignmentX = AlignmentX.Left,
                    AlignmentY = AlignmentY.Top,
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Viewbox = new Rect(0, 0, popW, popH)
                },
                null,
                new Rect(drawX, drawY, popW, popH));
        }

        SaveVisualToPng(dv, rootW, rootH, outputPath);
    }

    private async Task CaptureRootWithDialogPngAsync(Window dlg, string outputPath)
    {
        dlg.ShowActivated = false;
        dlg.ShowInTaskbar = false;
        dlg.WindowStartupLocation = WindowStartupLocation.Manual;
        dlg.Left = -32000;
        dlg.Top = -32000;

        dlg.Show();
        await WaitForRenderAsync(140);

        ModalBackdropOverlay.Visibility = Visibility.Visible;
        await WaitForRenderAsync(80);

        try
        {
            var root = GetRootElement();
            double rootW = root.ActualWidth > 0 ? root.ActualWidth : Width;
            double rootH = root.ActualHeight > 0 ? root.ActualHeight : Height;

            var dlgContent = (FrameworkElement)dlg.Content;
            dlgContent.UpdateLayout();
            double dlgW = dlgContent.ActualWidth > 0 ? dlgContent.ActualWidth : dlg.Width;
            double dlgH = dlgContent.ActualHeight > 0 ? dlgContent.ActualHeight : dlg.Height;
            if (dlgW <= 0 || dlgH <= 0)
            {
                throw new InvalidOperationException($"Dialog '{dlg.Title}' failed to measure (size={dlgW}x{dlgH}).");
            }

            const double captionH = 32.0;
            double totalH = captionH + dlgH;
            double boxX = Math.Round((rootW - dlgW) / 2.0);
            double boxY = Math.Round((rootH - totalH) / 2.0);
            var frameRect = new Rect(boxX, boxY, dlgW, totalH);

            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                // Base MainWindow + ModalBackdropOverlay
                dc.DrawRectangle(Background ?? Brushes.Black, null, new Rect(0, 0, rootW, rootH));
                dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None }, null, new Rect(0, 0, rootW, rootH));

                // Elevated outer shadow
                DrawSoftShadow(dc, frameRect, cornerRadius: 0);

                // Dark caption strip (no min/max buttons)
                var captionRect = new Rect(boxX, boxY, dlgW, captionH);
                var captionBg = new SolidColorBrush(Color.FromRgb(0x14, 0x18, 0x22));
                var borderPen = new Pen(new SolidColorBrush(Color.FromRgb(0x3B, 0x4D, 0x70)), 1.0);
                dc.DrawRectangle(captionBg, borderPen, captionRect);

                var typeface = new Typeface(
                    new FontFamily("Microsoft YaHei UI, Segoe UI"),
                    FontStyles.Normal,
                    FontWeights.Normal,
                    FontStretches.Normal);
                var titleFormatted = new FormattedText(
                    dlg.Title ?? string.Empty,
                    CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    12.0,
                    new SolidColorBrush(Color.FromRgb(0xC8, 0xD4, 0xE8)),
                    DumpDpi / 96.0);
                dc.DrawText(titleFormatted, new Point(boxX + 14, boxY + (captionH - titleFormatted.Height) / 2.0));

                var closeFormatted = new FormattedText(
                    "×",
                    CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    15.0,
                    new SolidColorBrush(Color.FromRgb(0x9A, 0xA6, 0xBA)),
                    DumpDpi / 96.0);
                dc.DrawText(closeFormatted, new Point(boxX + dlgW - 24, boxY + (captionH - closeFormatted.Height) / 2.0 - 0.5));

                // Dialog content area directly below caption strip
                dc.DrawRectangle(
                    new VisualBrush(dlgContent)
                    {
                        Stretch = Stretch.None,
                        AlignmentX = AlignmentX.Left,
                        AlignmentY = AlignmentY.Top
                    },
                    null,
                    new Rect(boxX, boxY + captionH, dlgW, dlgH));
            }

            SaveVisualToPng(dv, rootW, rootH, outputPath);
        }
        finally
        {
            try { dlg.Close(); } catch { }
            ModalBackdropOverlay.Visibility = Visibility.Collapsed;
            await WaitForRenderAsync(60);
        }
    }

    private static void DrawSoftShadow(DrawingContext dc, Rect rect, double cornerRadius)
    {
        var layers = new (double Expand, double OffsetY, byte Alpha)[]
        {
            (18, 10, 0x18),
            (12, 7, 0x22),
            (7, 4, 0x2E),
            (3, 2, 0x38)
        };
        foreach (var (expand, offsetY, alpha) in layers)
        {
            var r = new Rect(
                rect.X - expand,
                rect.Y - expand + offsetY,
                rect.Width + expand * 2,
                rect.Height + expand * 2);
            var brush = new SolidColorBrush(Color.FromArgb(alpha, 0, 0, 0));
            dc.DrawRoundedRectangle(brush, null, r, cornerRadius + expand * 0.4, cornerRadius + expand * 0.4);
        }
    }
}
