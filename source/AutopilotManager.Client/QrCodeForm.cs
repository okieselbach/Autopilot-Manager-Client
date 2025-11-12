using AutopilotManager.Clients;
using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AutopilotManager.Client
{
    public partial class QrCodeForm : Form
    {
        private readonly Bitmap _idQrCodeImage;
        private readonly Bitmap _qrCodeNoSelfServiceImage;
        private readonly Models.SystemInformation _systemInformation;
        private readonly BackendClient _backendClient;
        private readonly string _backendUrl;
        private readonly string _preCheckErrorMessage;
        private readonly Stopwatch _stopWatch;
        private readonly bool _endpointsValidationResult;
        private bool _quietMode;
        private bool _noWait;
        private bool _skipHardwareHashUpload;
        private Image _currentOverlayImage; // To track the current overlay image for memory cleanup
        private System.Windows.Forms.Timer _rebootCountdownTimer;
        private int _rebootCountdownSeconds = 15;
        private string _originalRebootButtonText;
        private bool _autoCountdownEnabled;
        private bool _rebootEnabled;

        public QrCodeForm(Bitmap idQrCodeImage, 
            Bitmap qrCodeNoSelfServiceImage,
            Models.SystemInformation systemInformation, 
            BackendClient backendClient, 
            string backendUrl, 
            string preCheckErrorMessage, 
            bool endpointsValidationResult,
            bool skipHardwareHashUpload,
            bool autoCountdownEnabled = false,
            bool rebootEnabled = false)
        {
            _idQrCodeImage = idQrCodeImage;
            _qrCodeNoSelfServiceImage = qrCodeNoSelfServiceImage;
            _systemInformation = systemInformation;
            _backendClient = backendClient;
            _backendUrl = backendUrl;
            _stopWatch = new Stopwatch();
            _preCheckErrorMessage = preCheckErrorMessage;
            _endpointsValidationResult = endpointsValidationResult;
            _quietMode = false;
            _skipHardwareHashUpload = skipHardwareHashUpload;
            _autoCountdownEnabled = autoCountdownEnabled;
            _rebootEnabled = rebootEnabled;

            _backendClient.ResultReceived += backendClient_ResultReceived;

            InitializeComponent();
        }

        /// <summary>
        /// Handles the FormClosing event to stop the countdown
        /// </summary>
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            StopRebootCountdown();
            base.OnFormClosing(e);
        }

        /// <summary>
        /// Handles keyboard input - ESC stops the reboot countdown
        /// </summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && _rebootCountdownTimer != null)
            {
                StopRebootCountdown();
                buttonCancel.Text = "&Finish";
                return true; // Key was handled
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>
        /// Sets a colored overlay over the background image
        /// </summary>
        /// <param name="overlayColor">The color of the overlay</param>
        /// <param name="opacity">The transparency of the overlay (0.0 - 1.0)</param>
        private void SetBackgroundColorOverlay(Color overlayColor, float opacity = 0.7f)
        {
            // Freigabe des vorherigen Overlay-Bildes
            if (_currentOverlayImage != null && _currentOverlayImage != AutopilotManager.Client.Properties.Resources.Win11Background)
            {
                _currentOverlayImage.Dispose();
            }

            // Create a new bitmap based on the original background image
            var originalImage = AutopilotManager.Client.Properties.Resources.Win11Background;
            var overlayImage = new Bitmap(originalImage.Width, originalImage.Height);

            using (var graphics = Graphics.FromImage(overlayImage))
            {
                // Draw the original background image
                graphics.DrawImage(originalImage, 0, 0, originalImage.Width, originalImage.Height);

                // Create a colored overlay with transparency
                using (var overlayBrush = new SolidBrush(Color.FromArgb((int)(255 * opacity), overlayColor)))
                {
                    graphics.FillRectangle(overlayBrush, 0, 0, originalImage.Width, originalImage.Height);
                }
            }

            // Set the new image as background and track it for memory cleanup
            _currentOverlayImage = overlayImage;
            this.BackgroundImage = overlayImage;
            tableLayoutPanel.BackgroundImage = overlayImage;
        }

        /// <summary>
        /// Removes the colored overlay and restores the original background image
        /// </summary>
        private void ClearBackgroundColorOverlay()
        {
            // Freigabe des aktuellen Overlay-Bildes
            if (_currentOverlayImage != null && _currentOverlayImage != AutopilotManager.Client.Properties.Resources.Win11Background)
            {
                _currentOverlayImage.Dispose();
                _currentOverlayImage = null;
            }

            var originalImage = AutopilotManager.Client.Properties.Resources.Win11Background;
            this.BackgroundImage = originalImage;
            tableLayoutPanel.BackgroundImage = originalImage;
        }

        /// <summary>
        /// Starts the automatic countdown for 15 seconds
        /// </summary>
        private void StartRebootCountdown()
        {
            _rebootCountdownSeconds = 15;
            _originalRebootButtonText = buttonCancel.Text;

            // Create timer for countdown
            _rebootCountdownTimer = new System.Windows.Forms.Timer();
            _rebootCountdownTimer.Interval = 1000; // 1 Sekunde
            _rebootCountdownTimer.Tick += RebootCountdownTimer_Tick;
            
            // Button-Text initial setzen
            UpdateRebootButtonText();
            
            // Timer starten
            _rebootCountdownTimer.Start();
        }

        /// <summary>
        /// Stops the reboot countdown
        /// </summary>
        private void StopRebootCountdown()
        {
            if (_rebootCountdownTimer != null)
            {
                _rebootCountdownTimer.Stop();
                _rebootCountdownTimer.Dispose();
                _rebootCountdownTimer = null;
            }

            // Restore original button text
            if (!string.IsNullOrEmpty(_originalRebootButtonText))
            {
                buttonCancel.Text = _originalRebootButtonText;
            }
        }

        /// <summary>
        /// Aktualisiert den Button-Text mit dem Countdown
        /// </summary>
        private void UpdateRebootButtonText()
        {
            if (_rebootCountdownSeconds > 0)
            {
                if (_rebootEnabled)
                {
                    buttonCancel.Text = $"&Reboot in {_rebootCountdownSeconds}s (Click or ESC to cancel)";
                }
                else
                {
                    buttonCancel.Text = $"&Close in {_rebootCountdownSeconds}s (Click or ESC to cancel)";
                }
            }
            else
            {
                if (_rebootEnabled)
                {
                    buttonCancel.Text = "&Rebooting...";
                }
                else
                {
                    buttonCancel.Text = "&Closing...";
                }
            }
        }

        /// <summary>
        /// Timer event for the countdown
        /// </summary>
        private void RebootCountdownTimer_Tick(object sender, EventArgs e)
        {
            _rebootCountdownSeconds--;
            
            if (_rebootCountdownSeconds <= 0)
            {
                // Countdown expired
                _rebootCountdownTimer.Stop();
                UpdateRebootButtonText();
                
                // Wait briefly so user can see the message
                Application.DoEvents();
                System.Threading.Thread.Sleep(500);
                
                if (_rebootEnabled)
                {
                    // Perform reboot when /reboot parameter is set
                    ExecuteReboot();
                }
                else
                {
                    // Only close application (default behavior)
                    this.Close();
                }
            }
            else
            {
                // Countdown aktualisieren
                UpdateRebootButtonText();
            }
        }

        /// <summary>
        /// Executes the system restart
        /// </summary>
        private void ExecuteReboot()
        {
            try
            {
                Process.Start("shutdown.exe", "-r -t 0");
            }
            catch (Exception ex)
            {
                // Fallback if shutdown.exe doesn't work
                MessageBox.Show($"Automatic restart failed: {ex.Message}\nPlease restart manually.", 
                              "Restart Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                Application.Exit();
            }
        }

        public void DisplayData(bool quietMode, bool noWait)
        {
            _quietMode = quietMode;
            _noWait = noWait;

            pictureBoxQrCode.Image = _idQrCodeImage;
            labelIdValue.Text = _systemInformation.Id.ToString();
            labelManufacturerValue.Text = _systemInformation.Manufacturer;
            labelModelValue.Text = _systemInformation.Model;
            labelSerialNumberValue.Text = _systemInformation.SerialNumber;
            labelRegisteredValue.Text = _preCheckErrorMessage;
            labelCancel.Visible = false;
            buttonRetry.Visible = false;

            if (_systemInformation.Action == "DELETE")
            {
                labelRegistered.Text = "Device deleted:";
            }

            if (_preCheckErrorMessage.ToLower().Contains("not allowed"))
            {
                Bitmap qrPlaceHolderImage = new Bitmap(80, 80);
                using (Graphics g = Graphics.FromImage(qrPlaceHolderImage))
                {
                    g.Clear(Color.White);
                }
                Pen blackPen = new Pen(Color.Black, 2);

                // draw a black cross
                using (var graphics = Graphics.FromImage(qrPlaceHolderImage))
                {
                    graphics.DrawLine(blackPen, 5, 5, 75, 75);
                    graphics.DrawLine(blackPen, 75, 5, 5, 75);
                }
                pictureBoxQrCode.Image = qrPlaceHolderImage;
            }

            if (_quietMode)
            {                
                Location = new Point(0, 0);
                Size = new Size(1, 1);
                Opacity = 0;
                ShowIcon = false;
                ShowInTaskbar = false;
            }

            ShowDialog();
        }

        private void buttonDone_Click(object sender, EventArgs e)
        {
            // Stop countdown if running
            StopRebootCountdown();

            if (buttonCancel.Text.StartsWith("&Reboot", StringComparison.OrdinalIgnoreCase) ||
                buttonCancel.Text.StartsWith("Reboot", StringComparison.OrdinalIgnoreCase) ||
                buttonCancel.Text.Contains("Reboot"))
            {
                ExecuteReboot();
            }
            else
            {
                Close();
                Dispose();
            }
        }

        private async void QrCodeForm_Shown(object sender, EventArgs e)
        {
            var success = false;

            if (_endpointsValidationResult)
            {
                labelEndpointsValue.Text = "Reachable";
            }
            else
            {
                labelEndpointsValue.Text = "Not all reachable!";
            }

            if (string.IsNullOrEmpty(_preCheckErrorMessage))
            {
                var firstRun = true;
                do
                {
                    if (!firstRun)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(10));
                    }

                    await _backendClient.GetResultAsync(_systemInformation, _backendUrl);

                    //if (labelRegisteredValue.Text.StartsWith("Queued", StringComparison.OrdinalIgnoreCase) ||
                    //    string.IsNullOrEmpty(labelRegisteredValue.Text))
                    if (firstRun)
                    {
                        _stopWatch.Start();
                        firstRun = false;
                    }
                    if (labelRegisteredValue.Text.StartsWith("Success", StringComparison.OrdinalIgnoreCase) ||
                        labelRegisteredValue.Text.StartsWith("Already registered", StringComparison.OrdinalIgnoreCase))
                    {
                        // SUCCESS - change colors
                        success = true;

                        // Set green overlay for success
                        SetBackgroundColorOverlay(Color.FromArgb(0, 117, 51), 0.6f);

                        if (_systemInformation.Action.StartsWith("import", StringComparison.OrdinalIgnoreCase) && !_skipHardwareHashUpload)
                        {
                            if (_rebootEnabled)
                            {
                                buttonCancel.Text = "&Reboot";
                            }
                            else
                            {
                                buttonCancel.Text = "&Finish";
                            }
                        }
                        else // Deletion request or Corporate Identifier upload processed
                        {
                            buttonCancel.Text = "&Finish";
                        }
                        
                        buttonCancel.BackColor = Color.FromArgb(0, 92, 40);
                        
                        labelCancel.ForeColor = Color.White;
                        labelCancel.Show();

                        if (_quietMode)
                        {
                            Application.Exit();
                        }
                        else
                        {
                            // Automatic countdown only for import operations and when enabled
                            if (_systemInformation.Action.StartsWith("import", StringComparison.OrdinalIgnoreCase) && 
                                !_skipHardwareHashUpload && 
                                _autoCountdownEnabled)
                            {
                                StartRebootCountdown();
                            }
                        }
                    }

                    if ((labelRegisteredValue.Text.StartsWith("Queued", StringComparison.OrdinalIgnoreCase) && _noWait) ||
                        (labelRegisteredValue.Text.StartsWith("Processing", StringComparison.OrdinalIgnoreCase) && _noWait))
                    {
                        break;
                    }

                } while (labelRegisteredValue.Text.StartsWith("Queued", StringComparison.OrdinalIgnoreCase) ||
                        labelRegisteredValue.Text.StartsWith("Processing", StringComparison.OrdinalIgnoreCase) ||
                        string.IsNullOrEmpty(labelRegisteredValue.Text));

                _stopWatch.Stop();
                labelRegisteredValue.Text += $" (elapsed time: {Math.Ceiling(_stopWatch.Elapsed.TotalMinutes)} minutes)";
                labelRegisteredValue.Refresh();

                if (_quietMode || _noWait)
                {
                    Environment.ExitCode = 1;
                    Application.Exit();
                }
            }

            if (!string.IsNullOrEmpty(_preCheckErrorMessage) || !success)
            {
                // FAILURE - change colors

                // Set red overlay for error
                SetBackgroundColorOverlay(Color.FromArgb(91, 0, 7), 0.6f);

                if (_systemInformation.Action.StartsWith("import", StringComparison.OrdinalIgnoreCase))
                {
                    buttonCancel.Text = "&Reboot";
                }
                else // Deletion request processed
                {
                    buttonCancel.Text = "&Finish";
                }
                
                buttonCancel.BackColor = Color.FromArgb(119, 0, 8);

                buttonRetry.BackColor = Color.FromArgb(119, 0, 8);
                buttonRetry.Show();

                labelCancel.ForeColor = Color.White;
                labelCancel.Show();

                labelProvisioningInformation.ForeColor = Color.FromArgb(254, 197, 114);

                if (!string.IsNullOrEmpty(_preCheckErrorMessage))
                {
                    if (_preCheckErrorMessage.StartsWith("delete", StringComparison.OrdinalIgnoreCase))
                    {
                        labelProvisioningInformation.Text = "The request is not allowed.";
                    }
                    else
                    {
                        labelProvisioningInformation.Text = "Your device is not allowed to be provisioned.";
                    }

                }
                else if (!success)
                {
                    labelProvisioningInformation.Text = $"Something went wrong, we couldn't {_systemInformation.Action.ToLower()} your device. Contact the IT admin to troubleshoot.";
                }
                else
                {
                    labelProvisioningInformation.ForeColor = Color.FromArgb(154, 205, 50);
                    labelProvisioningInformation.Text = $"Registered successful.";
                }

                if (_quietMode)
                {
                    Environment.ExitCode = 1;
                    Application.Exit();
                }
            }
        }

        private void backendClient_ResultReceived(object sender, Models.ResultEventArgs e)
        {
            if (e.Message == "Processing")
            {
                // poor man's animation :-) to signal we are working...
                var processingMaxAnimation = "Processing.....";

                if (labelRegisteredValue.Text.StartsWith("Queued") ||
                    string.IsNullOrEmpty(labelRegisteredValue.Text))
                {
                    labelRegisteredValue.Text = "Processing";
                    labelRegisteredValue.Refresh();
                }
                else if (labelRegisteredValue.Text.StartsWith("Processing") && 
                    !labelRegisteredValue.Text.StartsWith(processingMaxAnimation))
                {
                    labelRegisteredValue.Text += ".";
                    labelRegisteredValue.Refresh();
                }
                else if (labelRegisteredValue.Text.StartsWith(processingMaxAnimation))
                {
                    labelRegisteredValue.Text = "Processing.";
                    labelRegisteredValue.Refresh();
                }
            }
            else if (e.Message == "ApprovalMode")
            {
                pictureBoxQrCode.Image = _qrCodeNoSelfServiceImage;
                pictureBoxQrCode.Refresh();
                labelProvisioningInformation.Text = "Call your helpdesk to approve your request.";
            }
            else
            {
                labelRegisteredValue.Text = e.Message;
            }
        }

        private void labelCancel_Click(object sender, EventArgs e)
        {
            Application.Exit();
        }

        private void buttonRetry_Click(object sender, EventArgs e)
        {
            Close();
            DialogResult = DialogResult.Retry;
        }

        private void labelSerialNumber_DoubleClick(object sender, EventArgs e)
        {
            if (this.WindowState == FormWindowState.Maximized)
            {
                this.Size = new Size(800, 500);
                this.WindowState = FormWindowState.Normal;
                this.FormBorderStyle = FormBorderStyle.FixedToolWindow;
            }
            else
            {
                this.WindowState = FormWindowState.Maximized;
                this.FormBorderStyle = FormBorderStyle.None;
            }
        }

        private void labelSerialNumber_SizeChanged(object sender, EventArgs e)
        {
            if (this.WindowState == FormWindowState.Maximized)
            {
                this.FormBorderStyle = FormBorderStyle.None;
            }
        }

        private void buttonRetry_MouseHover(object sender, EventArgs e)
        {
            buttonRetry.BackColor = Color.FromArgb(0, 62, 146);
        }

        private void buttonCancel_MouseHover(object sender, EventArgs e)
        {
            buttonCancel.BackColor = Color.FromArgb(0, 62, 146);
        }

        private void buttonCancel_MouseLeave(object sender, EventArgs e)
        {
            buttonCancel.BackColor = Color.FromArgb(0, 103, 192);
        }

        private void buttonRetry_MouseLeave(object sender, EventArgs e)
        {
            buttonRetry.BackColor = Color.FromArgb(0, 103, 192);
        }
    }
}
