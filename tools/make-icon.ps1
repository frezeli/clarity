# Draws Clarity's app icon designs.
#   -Sheet <png>           : renders all designs side by side for picking
#   -Design A -Ico <path>  : writes a multi-size .ico (16..256) for one design
param([string]$Sheet, [string]$Design, [string]$Ico, [string]$Png)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

function Col($hex) { [Windows.Media.ColorConverter]::ConvertFromString($hex) }
function Solid($hex) { $b = New-Object Windows.Media.SolidColorBrush (Col $hex); $b.Freeze(); $b }
function Grad($a, $b) { New-Object Windows.Media.LinearGradientBrush (Col $a), (Col $b), (New-Object Windows.Point 0, 0), (New-Object Windows.Point 1, 1) }
function Pt($x, $y) { New-Object Windows.Point $x, $y }
function Pen($brush, $w, $cap = 'Round') { $p = New-Object Windows.Media.Pen $brush, $w; $p.StartLineCap = $p.EndLineCap = $cap; $p }
function Tile($dc, $brush) { $dc.DrawRoundedRectangle($brush, $null, (New-Object Windows.Rect 8, 8, 240, 240), 56, 56) }
function Arc($dc, $pen, $cx, $cy, $r, $fromDeg, $toDeg) {
    $a1 = $fromDeg * [math]::PI / 180; $a2 = $toDeg * [math]::PI / 180
    $g = New-Object Windows.Media.StreamGeometry; $c = $g.Open()
    $c.BeginFigure((Pt ($cx + $r * [math]::Cos($a1)) ($cy + $r * [math]::Sin($a1))), $false, $false)
    $large = [math]::Abs($toDeg - $fromDeg) -gt 180
    $c.ArcTo((Pt ($cx + $r * [math]::Cos($a2)) ($cy + $r * [math]::Sin($a2))), (New-Object Windows.Size $r, $r), 0, $large, 'Clockwise', $true, $false)
    $c.Close(); $g.Freeze(); $dc.DrawGeometry($null, $pen, $g)
}

$designs = [ordered]@{
    # A - Scope: dark tile, blue scope ring with four inward ticks, white centre dot
    'A' = @{ Name = 'Scope'; Draw = {
        param($dc)
        Tile $dc (Grad '#232836' '#0F1115')
        $blue = Solid '#4F8CFF'
        $dc.DrawEllipse($null, (Pen $blue 18), (Pt 128 128), 76, 76)
        $t = Pen $blue 16
        $dc.DrawLine($t, (Pt 128 40), (Pt 128 78)); $dc.DrawLine($t, (Pt 128 178), (Pt 128 216))
        $dc.DrawLine($t, (Pt 40 128), (Pt 78 128)); $dc.DrawLine($t, (Pt 178 128), (Pt 216 128))
        $dc.DrawEllipse([Windows.Media.Brushes]::White, $null, (Pt 128 128), 15, 15)
    } }
    # B - Lens C: blue tile, a white "C" that doubles as a scope ring, with a centre dot
    'B' = @{ Name = 'Lens C'; Draw = {
        param($dc)
        Tile $dc (Grad '#6A9EFF' '#2D5BD8')
        Arc $dc (Pen ([Windows.Media.Brushes]::White) 28) 128 128 72 40 320
        $dc.DrawEllipse([Windows.Media.Brushes]::White, $null, (Pt 128 128), 18, 18)
    } }
    # C - Gap cross: dark tile, bold white gap crosshair, blue centre dot
    'C' = @{ Name = 'Gap Cross'; Draw = {
        param($dc)
        Tile $dc (Grad '#232836' '#0F1115')
        $w = Pen ([Windows.Media.Brushes]::White) 24
        $dc.DrawLine($w, (Pt 128 52), (Pt 128 94)); $dc.DrawLine($w, (Pt 128 162), (Pt 128 204))
        $dc.DrawLine($w, (Pt 52 128), (Pt 94 128)); $dc.DrawLine($w, (Pt 162 128), (Pt 204 128))
        $dc.DrawEllipse((Solid '#4F8CFF'), $null, (Pt 128 128), 17, 17)
    } }
    # D - Prism: cyan-to-violet tile, white diamond outline with a centre dot
    'D' = @{ Name = 'Prism'; Draw = {
        param($dc)
        Tile $dc (Grad '#38E1FF' '#7A5CFF')
        $g = New-Object Windows.Media.StreamGeometry; $c = $g.Open()
        $c.BeginFigure((Pt 128 50), $false, $true)
        foreach ($p in @((Pt 206 128), (Pt 128 206), (Pt 50 128))) { $c.LineTo($p, $true, $true) }
        $c.Close(); $g.Freeze()
        $pen = Pen ([Windows.Media.Brushes]::White) 22; $pen.LineJoin = 'Round'
        $dc.DrawGeometry($null, $pen, $g)
        $dc.DrawEllipse([Windows.Media.Brushes]::White, $null, (Pt 128 128), 17, 17)
    } }
}

function Render($draw, [int]$size) {
    $dv = New-Object Windows.Media.DrawingVisual
    $dc = $dv.RenderOpen()
    $dc.PushTransform((New-Object Windows.Media.ScaleTransform ($size / 256.0), ($size / 256.0)))
    & $draw $dc
    $dc.Pop(); $dc.Close()
    $rtb = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($dv); $rtb.Freeze(); $rtb
}
function PngBytes($bmp) {
    $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $ms = New-Object IO.MemoryStream; $enc.Save($ms)
    , [byte[]]$ms.ToArray()   # leading comma stops PowerShell unrolling the array
}

if ($Sheet) {
    $cell = 300; $W = $cell * $designs.Count; $H = 360
    $dv = New-Object Windows.Media.DrawingVisual; $dc = $dv.RenderOpen()
    $dc.DrawRectangle((Solid '#0F1115'), $null, (New-Object Windows.Rect 0, 0, $W, $H))
    $tf = New-Object Windows.Media.Typeface 'Segoe UI Semibold'
    $i = 0
    foreach ($k in $designs.Keys) {
        $x = $i * $cell
        $dc.DrawImage((Render $designs[$k].Draw 200), (New-Object Windows.Rect ($x + 50), 20, 200, 200))
        # small sizes, as they appear in the taskbar / title bar
        $dc.DrawImage((Render $designs[$k].Draw 48), (New-Object Windows.Rect ($x + 70), 240, 48, 48))
        $dc.DrawImage((Render $designs[$k].Draw 32), (New-Object Windows.Rect ($x + 134), 248, 32, 32))
        $dc.DrawImage((Render $designs[$k].Draw 16), (New-Object Windows.Rect ($x + 182), 256, 16, 16))
        $ft = New-Object Windows.Media.FormattedText "$k  -  $($designs[$k].Name)", ([Globalization.CultureInfo]::InvariantCulture), 'LeftToRight', $tf, 20, ([Windows.Media.Brushes]::White)
        $dc.DrawText($ft, (Pt ($x + 150 - $ft.Width / 2) 310))
        $i++
    }
    $dc.Close()
    $rtb = New-Object Windows.Media.Imaging.RenderTargetBitmap $W, $H, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($dv)
    [IO.File]::WriteAllBytes($Sheet, (PngBytes $rtb))
}

if ($Design) {
    $draw = $designs[$Design].Draw
    if ($Png) { [IO.File]::WriteAllBytes($Png, (PngBytes (Render $draw 64))) }   # sidebar logo, shown at 30 px
    if ($Ico) {
        # .ico with PNG-compressed frames (supported since Windows Vista)
        $sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
        $frames = New-Object 'Collections.Generic.List[byte[]]'
        foreach ($s in $sizes) { $frames.Add((PngBytes (Render $draw $s))) }
        $ms = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $ms
        $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
        $offset = 6 + 16 * $sizes.Count
        for ($j = 0; $j -lt $sizes.Count; $j++) {
            $s = $sizes[$j]; $d = $frames[$j]
            $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
            $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$d.Length); $bw.Write([uint32]$offset)
            $offset += $d.Length
        }
        foreach ($d in $frames) { $bw.Write($d) }
        $bw.Flush(); [IO.File]::WriteAllBytes($Ico, $ms.ToArray())
    }
}
