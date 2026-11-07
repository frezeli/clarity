# Generates Clarity's built-in crosshair PNGs into assets\crosshairs.
# Every crosshair is drawn on a 48x48 transparent canvas, centred on (24,24),
# white (or coloured) with a 1px dark outline so it reads on any background.
#   powershell -STA -File tools\make-crosshairs.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$out = Join-Path $PSScriptRoot '..\assets\crosshairs'
New-Item -ItemType Directory -Force $out | Out-Null
Get-ChildItem $out -Filter *.png | Remove-Item

$S = 48; $C = 24
$white = [Windows.Media.Brushes]::White
function Brush($hex) { $b = New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString($hex)); $b.Freeze(); $b }
$outline = Brush '#DC000000'
function Rect4($x, $y, $w, $h) { New-Object Windows.Rect $x, $y, $w, $h }
function Pt($x, $y) { New-Object Windows.Point $x, $y }

# Boxes: outlines first, then fills, so an outline never covers a neighbouring box.
function Boxes($dc, $fill, $rects) {
    foreach ($r in $rects) { $dc.DrawRectangle($outline, $null, (Rect4 ($r.X - 1) ($r.Y - 1) ($r.Width + 2) ($r.Height + 2))) }
    foreach ($r in $rects) { $dc.DrawRectangle($fill, $null, $r) }
}
# Strokes (lines, circles, polygons): 4px dark pen under a 2px coloured pen.
function Pens($fill) {
    $o = New-Object Windows.Media.Pen $outline, 4; $o.StartLineCap = $o.EndLineCap = 'Square'; $o.LineJoin = 'Miter'
    $f = New-Object Windows.Media.Pen $fill, 2;    $f.StartLineCap = $f.EndLineCap = 'Square'; $f.LineJoin = 'Miter'
    @($o, $f)
}
function Lines($dc, $fill, $segs) {
    foreach ($pen in (Pens $fill)) { foreach ($s in $segs) { $dc.DrawLine($pen, (Pt $s[0] $s[1]), (Pt $s[2] $s[3])) } }
}
function Ring($dc, $fill, $r) {
    foreach ($pen in (Pens $fill)) { $dc.DrawEllipse($null, $pen, (Pt $C $C), $r, $r) }
}
function Poly($dc, $fill, $pts, [bool]$closed) {
    $g = New-Object Windows.Media.StreamGeometry
    $ctx = $g.Open(); $ctx.BeginFigure((Pt $pts[0][0] $pts[0][1]), $false, $closed)
    for ($i = 1; $i -lt $pts.Count; $i++) { $ctx.LineTo((Pt $pts[$i][0] $pts[$i][1]), $true, $false) }
    $ctx.Close(); $g.Freeze()
    foreach ($pen in (Pens $fill)) { $dc.DrawGeometry($null, $pen, $g) }
}
function RoundDot($dc, $fill, $r) {
    $dc.DrawEllipse($outline, $null, (Pt $C $C), ($r + 1), ($r + 1))
    $dc.DrawEllipse($fill, $null, (Pt $C $C), $r, $r)
}

# Arms are 2px thick, centred on the pixel boundary at 24.
function Arms($gap, $len, [string[]]$which = @('l', 'r', 'u', 'd')) {
    $a = @()
    if ($which -contains 'l') { $a += Rect4 ($C - $gap - $len) 23 $len 2 }
    if ($which -contains 'r') { $a += Rect4 ($C + $gap) 23 $len 2 }
    if ($which -contains 'u') { $a += Rect4 23 ($C - $gap - $len) 2 $len }
    if ($which -contains 'd') { $a += Rect4 23 ($C + $gap) 2 $len }
    $a
}
$dot2 = Rect4 23 23 2 2
$dot4 = Rect4 22 22 4 4

function Make($name, [scriptblock]$draw, [bool]$aliased = $true) {
    $dv = New-Object Windows.Media.DrawingVisual
    if ($aliased) { [Windows.Media.RenderOptions]::SetEdgeMode($dv, 'Aliased') }
    $dc = $dv.RenderOpen(); & $draw $dc; $dc.Close()
    $rtb = New-Object Windows.Media.Imaging.RenderTargetBitmap $S, $S, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $rtb.Render($dv)
    $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $conv = New-Object Windows.Media.Imaging.FormatConvertedBitmap $rtb, ([Windows.Media.PixelFormats]::Bgra32), $null, 0
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($conv))
    $fs = [IO.File]::Create((Join-Path $out "$name.png")); $enc.Save($fs); $fs.Dispose()
}

$green = Brush '#2BFF88'; $cyan = Brush '#38E1FF'

Make 'Dot Small'    { param($dc) Boxes $dc $white @($dot2) }
Make 'Dot'          { param($dc) Boxes $dc $white @($dot4) }
Make 'Dot Round'    { param($dc) RoundDot $dc $white 3.5 } $false
Make 'Plus Small'   { param($dc) Boxes $dc $white @((Rect4 17 23 14 2), (Rect4 23 17 2 14)) }
Make 'Plus'         { param($dc) Boxes $dc $white @((Rect4 12 23 24 2), (Rect4 23 12 2 24)) }
Make 'Plus Gap'     { param($dc) Boxes $dc $white (Arms 4 9) }
Make 'Plus Gap Dot' { param($dc) Boxes $dc $white ((Arms 4 9) + $dot2) }
Make 'Plus Wide'    { param($dc) Boxes $dc $white (Arms 8 10) }
Make 'T'            { param($dc) Boxes $dc $white (Arms 4 9 'l', 'r', 'd') }
Make 'T Dot'        { param($dc) Boxes $dc $white ((Arms 4 9 'l', 'r', 'd') + $dot2) }
Make 'X'            { param($dc) Lines $dc $white @(@(15, 15, 33, 33), @(33, 15, 15, 33)) } $false
Make 'X Gap'        { param($dc) Lines $dc $white @(@(14, 14, 20, 20), @(28, 28, 34, 34), @(34, 14, 28, 20), @(20, 28, 14, 34)) } $false
Make 'Circle'       { param($dc) Ring $dc $white 10 } $false
Make 'Circle Dot'   { param($dc) Ring $dc $white 11; RoundDot $dc $white 1.5 } $false
Make 'Circle Plus'  { param($dc) Ring $dc $white 14; Boxes $dc $white (Arms 4 7) } $false
Make 'Chevron'      { param($dc) Poly $dc $white @(@(15, 31), @(24, 22), @(33, 31)) $false } $false
Make 'Square Dot'   { param($dc) Poly $dc $white @(@(15, 15), @(33, 15), @(33, 33), @(15, 33)) $true; Boxes $dc $white @($dot2) }
Make 'Diamond'      { param($dc) Poly $dc $white @(@(24, 12), @(36, 24), @(24, 36), @(12, 24)) $true } $false
Make 'Green Dot'    { param($dc) RoundDot $dc $green 3.5 } $false
Make 'Cyan Plus Gap' { param($dc) Boxes $dc $cyan (Arms 4 9) }

Get-ChildItem $out -Filter *.png | Select-Object Name, Length

# Extra coloured crosshairs that ship through the online gallery instead of the exe.
$out = Join-Path $PSScriptRoot '..\gallery\crosshairs'
New-Item -ItemType Directory -Force $out | Out-Null
$red = Brush '#FF4D5E'; $yellow = Brush '#FFE14D'; $magenta = Brush '#FF5CE1'
Make 'Red Dot'            { param($dc) RoundDot $dc $red 3.5 } $false
Make 'Yellow Plus Gap'    { param($dc) Boxes $dc $yellow (Arms 4 9) }
Make 'Magenta Circle Dot' { param($dc) Ring $dc $magenta 11; RoundDot $dc $magenta 1.5 } $false
Make 'Green Plus Small'   { param($dc) Boxes $dc $green @((Rect4 17 23 14 2), (Rect4 23 17 2 14)) }
Get-ChildItem $out -Filter *.png | Select-Object Name, Length
