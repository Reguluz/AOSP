# Render original J-SONIC signal diagrams at 3x the 64-unit design grid.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
$icons = @'
AngTuner F4F9FF B9D3F4 1156B4 548CC9 M11,40 Q17,32 22,40 T33,40 L39,25 H53|M12,26 H25 M19,19 L25,26 19,33 M38,15 H51
KuoStereo 234D43 091A19 8BEBCA E1B472 M23,20 L11,32 23,44 M41,20 L53,32 41,44 M12,32 H23 M41,32 H52|M32,15 V49
KuoVelvet 255548 102420 8AE8C1 F7D69C M10,23 Q32,9 54,23 M14,34 Q32,22 50,34 M18,45 Q32,35 46,45|M29,50 H35
LanReverb 493659 1D1429 E1B5FF F7BA7F M22,18 V46 M30,22 V42 M38,25 V39 M46,28 V36 M54,31 V33|M12,12 V52
NianSaturator 364C60 101D2A F2B35F 95C9EC M12,47 H20 C32,47 32,17 44,17 H52|M13,17 H22 M42,47 H51
QinSynth 813548 2C101F FFD3D9 FF9A83 M12,39 V19 L25,29 V19 L38,29 V19 L51,29|M12,46 C19,32 25,32 32,44 S45,55 52,41
RenTape 693B32 241713 FFE0AF F4966F M30,27 A9,9 0 1 1 12,27 A9,9 0 1 1 30,27 M52,27 A9,9 0 1 1 34,27 A9,9 0 1 1 52,27 M20,27 H22 M42,27 H44|M13,37 L21,46 H43 L51,37
RenTransformer 754432 271812 FFB377 FFE4B0 M13,14 C27,14 27,26 13,26 C27,26 27,38 13,38 C27,38 27,50 13,50 M51,14 C37,14 37,26 51,26 C37,26 37,38 51,38 C37,38 37,50 51,50|M29,15 V49 M35,15 V49
ShunDeEsser 263F64 0D172B 95CAFF FFD38A M11,40 L17,28 23,46 29,21 35,46 41,36 47,42 53,39|M45,13 V27 M39,21 L45,27 51,21
TanTransient 3D5152 142426 9EDDD3 F8BD8C M11,46 H18 L23,13 Q28,44 52,46|M35,21 H49 M42,14 V28
XuanPhase 3C424D 161821 B9C6F7 F3B171 M11,32 C18,10 25,10 32,32 S46,54 53,32|M11,32 C18,54 25,54 32,32 S46,10 53,32
YinyangCompressor 384756 10161C DCE9F5 EBB068 M13,50 L32,31 51,24|M13,14 L24,25 M14,25 H24 V15 M39,48 V38 H49 M39,38 L50,49
ZaoDrive 48352A 181411 FBC083 FFE0BB M10,34 L19,19 H28 L36,45 H45 L54,30|M11,45 H22 M42,19 H53
'@
function Get-IconColor([string]$hex) {
    [Windows.Media.ColorConverter]::ConvertFromString("#"+$hex)
}
foreach ($line in $icons.Split([char]10)) {
    $name, $top, $bottom, $primary, $accent, $paths = $line.Trim() -split ' ',6
    $visual = [Windows.Media.DrawingVisual]::new()
    $dc = $visual.RenderOpen()
    $dc.PushTransform([Windows.Media.ScaleTransform]::new(3,3))
    $gradient = [Windows.Media.LinearGradientBrush]::new((Get-IconColor $top),(Get-IconColor $bottom),70.0)
    $rim = [Windows.Media.Pen]::new([Windows.Media.SolidColorBrush]::new((Get-IconColor "55$primary")),1)
    $dc.DrawRoundedRectangle($gradient,$rim,[Windows.Rect]::new(0.5,0.5,63,63),13,13)
    $layers = $paths.Split('|')
    $index = 0
    foreach ($color in @($primary,$accent)) {
        $pen = [Windows.Media.Pen]::new([Windows.Media.SolidColorBrush]::new((Get-IconColor $color)),3.5)
        $pen.StartLineCap = $pen.EndLineCap = $pen.LineJoin = 'Round'
        $dc.DrawGeometry($null,$pen,[Windows.Media.Geometry]::Parse($layers[$index++]))
    }
    $dc.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(192,192,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.File]::Create((Join-Path $PSScriptRoot "J-SONIC-$name.png"))
    try { $encoder.Save($stream) } finally { $stream.Dispose() }
}
