using System.Drawing;
using System.Windows.Forms;
using Raccoonwatch.Infrastructure;
using Raccoonwatch.Models;
using Raccoonwatch.Services;

namespace Raccoonwatch.UI;

/// <summary>Terminal-style read-only view of captured process output.</summary>
public sealed class ProcessOutputForm : Form
{
    private readonly IOutputStore _output;
    private readonly ISettingsService _settings;
    private readonly IProcessManager _processes;
    private readonly ComboBox _selector = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 240
    };
    private readonly RichTextBox _box = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        BackColor = Color.FromArgb(30, 30, 30),
        ForeColor = Color.FromArgb(220, 220, 220),
        Font = new Font("Cascadia Mono", 10F, FontStyle.Regular, GraphicsUnit.Point),
        WordWrap = false,
        ScrollBars = RichTextBoxScrollBars.Both,
        DetectUrls = false
    };
    private readonly CheckBox _pause = new() { Text = "Pause follow", AutoSize = true };
    private readonly CheckBox _timestamps = new() { Text = "Timestamps", AutoSize = true, Checked = true };
    private readonly NumericUpDown _fontSize = new()
    {
        Minimum = 7,
        Maximum = 20,
        Increment = 1,
        Value = 10,
        Width = 52
    };
    private readonly Button _startButton;
    private readonly Button _restartButton;
    private readonly Button _stopButton;
    private readonly Button _updateButton;

    private ProcessDefinition? _currentDefinition;
    private Guid _currentId;

    public ProcessOutputForm(IOutputStore output, ISettingsService settings, IProcessManager processes)
    {
        _output = output;
        _settings = settings;
        _processes = processes;

        _startButton = CreateButton("Start", (_, _) => _ = StartCurrentAsync(), 70);
        _restartButton = CreateButton("Restart", (_, _) => _ = RestartCurrentAsync());
        _stopButton = CreateButton("Stop", (_, _) => _ = StopCurrentAsync(), 70);
        _updateButton = CreateButton("Update", (_, _) => _ = UpdateCurrentAsync());

        Text = "raccoonwatch — Process Output";
        Icon = AppIcon.Create();
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(640, 360);
        Size = new Size(900, 560);

        BuildUi();
        RefreshProcessList();
        _output.OutputReceived += OnOutputReceived;
        _settings.Changed += OnSettingsChanged;
        _processes.StateChanged += OnProcessStateChanged;
    }

    public void SetProcess(Guid definitionId)
    {
        _currentId = definitionId;

        var definitions = _settings.Settings.Processes;
        var definition = definitions.FirstOrDefault(p => p.Id == definitionId);
        _currentDefinition = definition;
        if (definition is not null)
        {
            _selector.SelectedValue = definitionId;
        }

        Text = $"raccoonwatch — Output — {definition?.DisplayName ?? "Process"}";
        LoadSnapshot();
        UpdateToolbarState();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        e.Cancel = true;
        Hide();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _output.OutputReceived -= OnOutputReceived;
            _settings.Changed -= OnSettingsChanged;
            _processes.StateChanged -= OnProcessStateChanged;
        }

        base.Dispose(disposing);
    }

    private void BuildUi()
    {
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(6),
            BackColor = SystemColors.Control
        };
        toolbar.Controls.Add(CreateAppIcon());
        toolbar.Controls.Add(_startButton);
        toolbar.Controls.Add(_restartButton);
        toolbar.Controls.Add(_stopButton);
        toolbar.Controls.Add(_updateButton);
        toolbar.Controls.Add(new Label { Text = "Process:", AutoSize = true, Padding = new Padding(8, 8, 4, 0) });
        toolbar.Controls.Add(_selector);
        toolbar.Controls.Add(_pause);
        toolbar.Controls.Add(_timestamps);
        toolbar.Controls.Add(new Label { Text = "Font:", AutoSize = true, Padding = new Padding(6, 8, 2, 0) });
        toolbar.Controls.Add(_fontSize);
        toolbar.Controls.Add(CreateButton("Save…", (_, _) => SaveOutput()));
        toolbar.Controls.Add(CreateButton("Clear", (_, _) =>
        {
            _output.Clear(_currentId);
            _box.Clear();
        }));
        toolbar.Controls.Add(CreateButton("Close", (_, _) => Hide()));
        _fontSize.ValueChanged += (_, _) => UpdateFont();
        _selector.SelectedIndexChanged += (_, _) =>
        {
            if (_selector.SelectedValue is Guid id)
            {
                SetProcess(id);
            }
        };

        Controls.Add(_box);
        Controls.Add(toolbar);
    }

    private static Button CreateButton(string text, EventHandler onClick, int width = 80)
    {
        var button = new Button { Text = text, AccessibleName = text, Width = width, Height = 30 };
        button.Click += onClick;
        return button;
    }

    private static PictureBox CreateAppIcon()
    {
        using var appIcon = AppIcon.Create();
        using var sized = new Icon(appIcon, new Size(32, 32));

        return new PictureBox
        {
            Image = sized.ToBitmap(),
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(32, 32),
            Margin = new Padding(0, 3, 8, 0),
            AccessibleName = "raccoonwatch"
        };
    }

    private async Task StartCurrentAsync()
    {
        var definition = _currentDefinition;
        if (definition is null)
        {
            return;
        }

        await ExecuteAsync(() => _processes.StartAsync(definition));
    }

    private async Task RestartCurrentAsync()
    {
        var definition = _currentDefinition;
        if (definition is null)
        {
            return;
        }

        await ExecuteAsync(() => _processes.RestartAsync(definition));
    }

    private async Task StopCurrentAsync()
    {
        if (_currentDefinition is { } definition)
        {
            await ExecuteAsync(() => _processes.StopAsync(definition.Id));
        }
    }

    private async Task UpdateCurrentAsync()
    {
        var definition = _currentDefinition;
        if (definition is null || string.IsNullOrWhiteSpace(definition.UpdateCommandPath))
        {
            return;
        }

        try
        {
            _updateButton.Enabled = false;
            using var process = UpdateCommandLauncher.Launch(
                definition.UpdateCommandPath, definition.UpdateArguments);
            await process.WaitForExitAsync();

            if (process.ExitCode != 0)
            {
                MessageBox.Show(
                    $"Update command exited with code {process.ExitCode}.",
                    "raccoonwatch",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not run the update command: {ex.Message}",
                "raccoonwatch",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            UpdateToolbarState();
        }
    }

    private async Task ExecuteAsync(Func<Task<ProcessResult>> action)
    {
        try
        {
            var result = await action();
            if (!result.Success)
            {
                MessageBox.Show(
                    result.Error ?? "Operation failed.",
                    "raccoonwatch",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "raccoonwatch", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            UpdateToolbarState();
        }
    }

    private void UpdateToolbarState()
    {
        var definition = _settings.Settings.Processes.FirstOrDefault(p => p.Id == _currentId);
        _currentDefinition = definition;
        var status = definition is null
            ? ProcessStatus.Unknown
            : _processes.GetState(definition.Id).Status;

        _startButton.Enabled = definition is not null &&
                               (status is ProcessStatus.Stopped or ProcessStatus.Exited or
                                   ProcessStatus.Failed or ProcessStatus.Unknown);
        _restartButton.Enabled = definition is not null &&
                                 (status is ProcessStatus.Running or ProcessStatus.Exited or
                                     ProcessStatus.Failed);
        _stopButton.Enabled = definition is not null &&
                              (status is ProcessStatus.Running or ProcessStatus.Starting or
                                  ProcessStatus.Stopping);
        _updateButton.Enabled = definition is not null &&
                                !string.IsNullOrWhiteSpace(definition.UpdateCommandPath);
    }

    private void RefreshProcessList()
    {
        var definitions = _settings.Settings.Processes
            .OrderBy(d => d.StartOrder)
            .ThenBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _selector.DataSource = definitions;
        _selector.DisplayMember = nameof(ProcessDefinition.DisplayName);
        _selector.ValueMember = nameof(ProcessDefinition.Id);
    }

    private void LoadSnapshot()
    {
        _box.Clear();
        foreach (var entry in _output.GetSnapshot(_currentId))
        {
            AppendEntry(entry);
        }

        ScrollToEnd();
    }

    private void AppendEntry(OutputEntry entry)
    {
        if (_box.IsDisposed)
        {
            return;
        }

        var prefix = (_timestamps.Checked ? $"{entry.Timestamp:HH:mm:ss} " : string.Empty) +
                     (entry.IsStandardError ? "[ERR] " : string.Empty);
        var defaultColor = entry.IsStandardError
            ? Color.FromArgb(255, 140, 140)
            : Color.FromArgb(220, 220, 220);

        if (prefix.Length > 0)
        {
            AppendColored(prefix, defaultColor);
        }

        foreach (var segment in AnsiTextParser.Parse(entry.Text))
        {
            AppendColored(segment.Text, segment.Foreground ?? defaultColor);
        }

        AppendColored(Environment.NewLine, defaultColor);
    }

    private void AppendColored(string text, Color color)
    {
        _box.SelectionStart = _box.TextLength;
        _box.SelectionColor = color;
        _box.AppendText(text);
    }

    private void UpdateFont()
    {
        _box.Font = new Font("Cascadia Mono", (float)_fontSize.Value, FontStyle.Regular, GraphicsUnit.Point);
    }

    private void SaveOutput()
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "Log files (*.log)|*.log|Text files (*.txt)|*.txt|All files (*.*)|*.*",
            FileName = $"raccoonwatch-output-{DateTimeOffset.Now:yyyyMMdd-HHmmss}.log"
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            File.WriteAllText(dialog.FileName, _box.Text, System.Text.Encoding.UTF8);
        }
    }

    private void ScrollToEnd()
    {
        _box.SelectionStart = _box.TextLength;
        _box.ScrollToCaret();
    }

    private void OnOutputReceived(object? sender, OutputBatchEventArgs e)
    {
        var relevant = e.Entries.Where(entry => entry.DefinitionId == _currentId).ToArray();
        if (relevant.Length == 0)
        {
            return;
        }

        RunOnUiThread(() =>
        {
            foreach (var entry in relevant)
            {
                AppendEntry(entry);
            }

            if (!_pause.Checked)
            {
                ScrollToEnd();
            }
        });
    }

    private void OnSettingsChanged(object? sender, EventArgs e) => RunOnUiThread(() =>
    {
        RefreshProcessList();
        UpdateToolbarState();
    });

    private void OnProcessStateChanged(object? sender, ProcessStateChangedEventArgs e)
    {
        if (e.DefinitionId == _currentId)
        {
            RunOnUiThread(UpdateToolbarState);
        }
    }

    private void RunOnUiThread(Action action)
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(action);
        }
        else
        {
            action();
        }
    }
}
