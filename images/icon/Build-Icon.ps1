<#
.SYNOPSIS
    Generates the Revit.TestRunner app icon (SVG master, PNGs and multi-size ICO)
    and copies the assets into the projects.
.DESCRIPTION
    Rendering uses WPF, so no external tools are required. Run on Windows:
        powershell -ExecutionPolicy Bypass -File images\icon\Build-Icon.ps1
#>
param(
    [switch] $NoCopy
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

$outDir   = $PSScriptRoot
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..\..')

# --- Design (256 x 256 canvas) -----------------------------------------------
$colorFrom = '#7C3AED'   # violet
$colorTo   = '#2563EB'   # blue
$flask     = 'M104,46 L104,98 L38,196 C26,214 36,232 60,232 L196,232 C220,232 230,214 218,196 L152,98 L152,46 Z'
$rim       = @{ X = 86; Y = 22; W = 84; H = 26; R = 13 }
$check     = 'M88,182 L116,208 L168,150'
$shine     = 'M118,62 L118,100'
$bubbles   = @( @{ X = 140; Y = 132; R = 7 }, @{ X = 118; Y = 150; R = 4.5 } )

function New-SvgText( [bool] $small ) {
    $checkWidth = if( $small ) { 30 } else { 20 }
    $sb = [System.Text.StringBuilder]::new()
    [void]$sb.AppendLine('<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">')
    [void]$sb.AppendLine('  <defs>')
    [void]$sb.AppendLine("    <linearGradient id=`"g`" x1=`"0`" y1=`"0`" x2=`"1`" y2=`"1`"><stop offset=`"0`" stop-color=`"$colorFrom`"/><stop offset=`"1`" stop-color=`"$colorTo`"/></linearGradient>")
    [void]$sb.AppendLine('  </defs>')
    [void]$sb.AppendLine("  <rect x=`"$($rim.X)`" y=`"$($rim.Y)`" width=`"$($rim.W)`" height=`"$($rim.H)`" rx=`"$($rim.R)`" fill=`"url(#g)`"/>")
    [void]$sb.AppendLine("  <path d=`"$flask`" fill=`"url(#g)`"/>")
    if( -not $small ) {
        [void]$sb.AppendLine("  <path d=`"$shine`" stroke=`"#FFFFFF`" stroke-opacity=`"0.35`" stroke-width=`"8`" stroke-linecap=`"round`" fill=`"none`"/>")
        foreach( $b in $bubbles ) {
            [void]$sb.AppendLine("  <circle cx=`"$($b.X)`" cy=`"$($b.Y)`" r=`"$($b.R)`" fill=`"#FFFFFF`" fill-opacity=`"0.55`"/>")
        }
    }
    [void]$sb.AppendLine("  <path d=`"$check`" stroke=`"#FFFFFF`" stroke-width=`"$checkWidth`" stroke-linecap=`"round`" stroke-linejoin=`"round`" fill=`"none`"/>")
    [void]$sb.AppendLine('</svg>')
    $sb.ToString()
}

function New-Brush( [string] $hex, [double] $opacity = 1.0 ) {
    $b = [System.Windows.Media.SolidColorBrush]::new( [System.Windows.Media.ColorConverter]::ConvertFromString( $hex ) )
    $b.Opacity = $opacity
    $b.Freeze()
    $b
}

function New-Pen( [System.Windows.Media.Brush] $brush, [double] $width ) {
    $p = [System.Windows.Media.Pen]::new( $brush, $width )
    $p.StartLineCap = 'Round'; $p.EndLineCap = 'Round'; $p.LineJoin = 'Round'
    $p.Freeze()
    $p
}

function Render-Png( [int] $size, [bool] $small ) {
    $gradient = [System.Windows.Media.LinearGradientBrush]::new(
        [System.Windows.Media.ColorConverter]::ConvertFromString( $colorFrom ),
        [System.Windows.Media.ColorConverter]::ConvertFromString( $colorTo ),
        [System.Windows.Point]::new( 0, 0 ), [System.Windows.Point]::new( 1, 1 ) )
    $gradient.Freeze()
    $white = New-Brush '#FFFFFF'

    $visual = [System.Windows.Media.DrawingVisual]::new()
    $dc = $visual.RenderOpen()
    $dc.PushTransform( [System.Windows.Media.ScaleTransform]::new( $size / 256.0, $size / 256.0 ) )

    $dc.DrawRoundedRectangle( $gradient, $null, [System.Windows.Rect]::new( $rim.X, $rim.Y, $rim.W, $rim.H ), $rim.R, $rim.R )
    $dc.DrawGeometry( $gradient, $null, [System.Windows.Media.Geometry]::Parse( $flask ) )
    if( -not $small ) {
        $dc.DrawGeometry( $null, (New-Pen (New-Brush '#FFFFFF' 0.35) 8), [System.Windows.Media.Geometry]::Parse( $shine ) )
        foreach( $b in $bubbles ) {
            $dc.DrawEllipse( (New-Brush '#FFFFFF' 0.55), $null, [System.Windows.Point]::new( $b.X, $b.Y ), $b.R, $b.R )
        }
    }
    $checkWidth = if( $small ) { 30 } else { 20 }
    $dc.DrawGeometry( $null, (New-Pen $white $checkWidth), [System.Windows.Media.Geometry]::Parse( $check ) )

    $dc.Pop()
    $dc.Close()

    $bmp = [System.Windows.Media.Imaging.RenderTargetBitmap]::new( $size, $size, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32 )
    $bmp.Render( $visual )

    $encoder = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add( [System.Windows.Media.Imaging.BitmapFrame]::Create( $bmp ) )
    $ms = [System.IO.MemoryStream]::new()
    $encoder.Save( $ms )
    , $ms.ToArray()
}

function Write-Ico( [string] $path, [int[]] $sizes ) {
    $images = foreach( $s in $sizes ) { , (Render-Png $s ($s -le 24)) }
    $fs = [System.IO.File]::Create( $path )
    $w = [System.IO.BinaryWriter]::new( $fs )
    $w.Write( [UInt16]0 ); $w.Write( [UInt16]1 ); $w.Write( [UInt16]$sizes.Count )
    $offset = 6 + 16 * $sizes.Count
    for( $i = 0; $i -lt $sizes.Count; $i++ ) {
        $s = $sizes[$i]; $len = $images[$i].Length
        $dim = if( $s -ge 256 ) { 0 } else { $s }
        $w.Write( [byte]$dim ); $w.Write( [byte]$dim ); $w.Write( [byte]0 ); $w.Write( [byte]0 )
        $w.Write( [UInt16]1 ); $w.Write( [UInt16]32 )
        $w.Write( [UInt32]$len ); $w.Write( [UInt32]$offset )
        $offset += $len
    }
    foreach( $img in $images ) { $w.Write( $img ) }
    $w.Close()
}

# --- Output -------------------------------------------------------------------
[System.IO.File]::WriteAllText( (Join-Path $outDir 'testrunner.svg'), (New-SvgText $false) )
[System.IO.File]::WriteAllText( (Join-Path $outDir 'testrunner-small.svg'), (New-SvgText $true) )

foreach( $s in 16, 32, 256 ) {
    [System.IO.File]::WriteAllBytes( (Join-Path $outDir "testrunner-$s.png"), (Render-Png $s ($s -le 24)) )
}
$ico = Join-Path $outDir 'testrunner.ico'
Write-Ico $ico @( 16, 24, 32, 48, 64, 128, 256 )

if( -not $NoCopy ) {
    $png = Join-Path $outDir 'testrunner-256.png'
    Copy-Item $png (Join-Path $repoRoot 'src\Revit.TestRunner.Addin\Commands\Pic\Testing.png') -Force
    Copy-Item $png (Join-Path $repoRoot 'src\Revit.TestRunner.Shared\Pic\Testing.png') -Force
    Copy-Item $ico (Join-Path $repoRoot 'src\Revit.TestRunner.Shared\Pic\Testing.ico') -Force
    Copy-Item $ico (Join-Path $repoRoot 'src\Revit.TestRunner.App\Testing.ico') -Force
    Copy-Item $ico (Join-Path $repoRoot 'src\Revit.TestRunner.Console\Testing.ico') -Force
}

Write-Host "Icon assets written to $outDir"
