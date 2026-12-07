# Small always-on-top "please wait" banner for the stats collection. Never takes focus, ignores mouse/touch, closes itself.
param([string]$Text = 'Collecting player stats - please do not touch the controller', [int]$Seconds = 120)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @'
using System; using System.Windows.Forms;
public class BannerForm : Form {
  protected override CreateParams CreateParams { get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x20 | 0x80 | 0x8; return cp; } }   // NOACTIVATE | TRANSPARENT | TOOLWINDOW | TOPMOST
  protected override bool ShowWithoutActivation { get { return true; } }
}
'@
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$f = New-Object BannerForm
$f.FormBorderStyle = 'None'; $f.ShowInTaskbar = $false; $f.TopMost = $true; $f.StartPosition = 'Manual'
$w = [int]($b.Width * 0.5); $h = [int]($b.Height * 0.045)
$f.Size = New-Object System.Drawing.Size($w, $h)
$f.Location = New-Object System.Drawing.Point(([int](($b.Width - $w) / 2)), ([int]($b.Height * 0.945)))
$f.BackColor = [System.Drawing.Color]::Black; $f.Opacity = 0.88
$l = New-Object System.Windows.Forms.Label
$l.Text = $Text; $l.ForeColor = [System.Drawing.Color]::White; $l.Dock = 'Fill'; $l.TextAlign = 'MiddleCenter'
$l.Font = New-Object System.Drawing.Font('Segoe UI', [float]($h * 0.32), [System.Drawing.FontStyle]::Bold)
$f.Controls.Add($l)
$timer = New-Object System.Windows.Forms.Timer; $timer.Interval = $Seconds * 1000
$timer.Add_Tick({ $f.Close() }); $timer.Start()
[void]$f.ShowDialog()
