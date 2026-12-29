#Requires -Version 5.1
<#
.SYNOPSIS
    Modern bilingual (ES/EN) 4-step WPF desktop wizard for TIA Portal Openness MCP.
.DESCRIPTION
    Designed for non-programmers: double-click setup-mcp.bat to configure TIA Portal
    versions, build the engine, activate the Windows Openness permission, pick a plain-
    language AI safety level, and select compatible AI apps — without typing any command.
.PARAMETER Lang
    Optional UI language override ("es" or "en"). Defaults to OS UI culture.
.PARAMETER SelfTest
    Loads the XAML wizard, tests step navigation, EN/ES live switching, host detection,
    and CLI argument generation without displaying the modal window. Exits 0 on success.
#>
param(
    [ValidateSet("", "en", "es")]
    [string]$Lang = "",
    [switch]$SelfTest,
    [string]$CaptureDir = ""
)

$ErrorActionPreference = "Stop"

try {
    Add-Type -AssemblyName PresentationFramework
    Add-Type -AssemblyName PresentationCore
    Add-Type -AssemblyName WindowsBase
} catch {
    Write-Error "WPF (PresentationFramework) could not be loaded: $($_.Exception.Message)"
    exit 99
}

$script:RepoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path
$script:BuildScript = Join-Path $script:RepoRoot "scripts\Build-Server.ps1"
$script:UiLang = if ($Lang) { $Lang } elseif ([System.Globalization.CultureInfo]::CurrentUICulture.TwoLetterISOLanguageName -eq "es") { "es" } else { "en" }
$script:CurrentStep = 1

function T([string]$en, [string]$es) {
    if ($script:UiLang -eq "es") { return $es }
    return $en
}

function Quote-Arg([string]$s) {
    if ($null -eq $s -or $s.Length -eq 0) { return '""' }
    if ($s -notmatch '[\s"]') { return $s }
    return '"' + ($s -replace '"', '\"') + '"'
}

function Test-OpennessPublicApi([string]$installRoot, [string]$ver) {
    if (-not $installRoot) { return $false }
    try {
        if (-not (Test-Path -LiteralPath $installRoot -ErrorAction SilentlyContinue)) { return $false }
    } catch { return $false }
    $apiDirs = @(
        (Join-Path $installRoot "PublicAPI\V$ver"),
        (Join-Path $installRoot "PublicAPI\V$ver\net48"),
        (Join-Path $installRoot "Bin\PublicAPI")
    )
    foreach ($d in $apiDirs) {
        try {
            if (-not (Test-Path -LiteralPath $d -ErrorAction SilentlyContinue)) { continue }
            if ((Test-Path -LiteralPath (Join-Path $d "Siemens.Engineering.dll") -ErrorAction SilentlyContinue) -or
                (Test-Path -LiteralPath (Join-Path $d "Siemens.Engineering.Base.dll") -ErrorAction SilentlyContinue)) {
                return $true
            }
        } catch { continue }
    }
    return $false
}

function Get-InstalledTiaVersions {
    $found = New-Object System.Collections.Generic.List[string]
    foreach ($ver in @("21", "20", "19")) {
        $detected = $false
        try {
            $opnsPath = (Get-ItemProperty -LiteralPath "HKLM:\SOFTWARE\Siemens\Automation\_InstalledSW\TIAP$ver\TIA_Opns" -Name "Path" -ErrorAction SilentlyContinue).Path
            if ($opnsPath -and (Test-OpennessPublicApi $opnsPath $ver)) { $detected = $true }
        } catch { }
        if (-not $detected) {
            try {
                $pubKey = "HKLM:\SOFTWARE\Siemens\Automation\Openness\$ver.0\PublicAPI"
                if (Test-Path -LiteralPath $pubKey -ErrorAction SilentlyContinue) {
                    foreach ($sub in (Get-ChildItem -LiteralPath $pubKey -ErrorAction SilentlyContinue)) {
                        $props = Get-ItemProperty -LiteralPath $sub.PSPath -ErrorAction SilentlyContinue
                        if ($props.'Siemens.Engineering.Base' -or $props.'Siemens.Engineering') { $detected = $true; break }
                        foreach ($fw in (Get-ChildItem -LiteralPath $sub.PSPath -ErrorAction SilentlyContinue)) {
                            $fprops = Get-ItemProperty -LiteralPath $fw.PSPath -ErrorAction SilentlyContinue
                            if ($fprops.'Siemens.Engineering.Base' -or $fprops.'Siemens.Engineering') { $detected = $true; break }
                        }
                        if ($detected) { break }
                    }
                }
            } catch { }
        }
        if (-not $detected) {
            $defaultDir = "C:\Program Files\Siemens\Automation\Portal V$ver"
            if (Test-OpennessPublicApi $defaultDir $ver) { $detected = $true }
        }
        if ($detected) { [void]$found.Add($ver) }
    }
    return @($found)
}

function Get-BuiltEnginePath([string]$ver) {
    $rt = Join-Path $script:RepoRoot "runtime\v$ver\TiaMcpServer.exe"
    try { if (Test-Path -LiteralPath $rt -ErrorAction SilentlyContinue) { return $rt } } catch { }
    $binSub = if ($ver -eq "19") { "bin-v19" } elseif ($ver -eq "20") { "bin-v20" } else { "bin" }
    $bin = Join-Path $script:RepoRoot "tools\tiaportal-mcp\src\TiaMcpServer\$binSub\Release\net48\TiaMcpServer.exe"
    try { if (Test-Path -LiteralPath $bin -ErrorAction SilentlyContinue) { return $bin } } catch { }
    return $null
}

function Get-AnyBuiltEngine {
    foreach ($v in @("21", "20", "19")) {
        $p = Get-BuiltEnginePath $v
        if ($p) { return $p }
    }
    return $null
}

function Test-OpennessGroup {
    try {
        $identity = [System.Security.Principal.WindowsIdentity]::GetCurrent()
        $principal = New-Object System.Security.Principal.WindowsPrincipal($identity)
        if ($principal.IsInRole("Siemens TIA Openness")) { return $true }
    } catch { }
    try {
        $groups = (& whoami /groups 2>$null | Out-String)
        if ($groups -match 'Siemens TIA Openness') { return $true }
    } catch { }
    return $false
}

function Get-KnownHosts {
    $appData = [Environment]::GetFolderPath([Environment+SpecialFolder]::ApplicationData)
    $userProfile = [Environment]::GetFolderPath([Environment+SpecialFolder]::UserProfile)
    $dshHome = if (-not [string]::IsNullOrWhiteSpace($env:DSH_HOME)) { $env:DSH_HOME } else { Join-Path $userProfile ".dsh" }
    $hosts = @(
        @{ Name = "Antigravity";      ConfigPath = (Join-Path $userProfile ".gemini\config\mcp_config.json"); Style = "JSON"; Hint = "~/.gemini/config/mcp_config.json" }
        @{ Name = "DeepSeek Harness"; ConfigPath = (Join-Path $dshHome "profiles\web\cordis.patch.yml"); Style = "YAML"; Hint = "~/.dsh/profiles/web/cordis.patch.yml" }
        @{ Name = "Cursor";           ConfigPath = (Join-Path $userProfile ".cursor\mcp.json"); Style = "JSON"; Hint = "~/.cursor/mcp.json" }
        @{ Name = "VS Code";          ConfigPath = (Join-Path $appData "Code\User\mcp.json"); Style = "JSON"; Hint = "%APPDATA%\Code\User\mcp.json" }
        @{ Name = "Claude Desktop";   ConfigPath = (Join-Path $appData "Claude\claude_desktop_config.json"); Style = "JSON"; Hint = "%APPDATA%\Claude\..." }
        @{ Name = "Claude Code";      ConfigPath = (Join-Path $userProfile ".claude.json"); Style = "JSON"; Hint = "~/.claude.json" }
        @{ Name = "Codex";            ConfigPath = (Join-Path $userProfile ".codex\config.toml"); Style = "TOML"; Hint = "~/.codex/config.toml" }
        @{ Name = "Gemini CLI";       ConfigPath = (Join-Path $userProfile ".gemini\settings.json"); Style = "JSON"; Hint = "~/.gemini/settings.json" }
        @{ Name = "Windsurf";         ConfigPath = (Join-Path $userProfile ".codeium\windsurf\mcp_config.json"); Style = "JSON"; Hint = "~/.codeium/windsurf/..." }
        @{ Name = "Cline";            ConfigPath = (Join-Path $appData "Code\User\globalStorage\saoudrizwan.claude-dev\settings\cline_mcp_settings.json"); Style = "JSON"; Hint = "VS Code globalStorage" }
    )
    foreach ($h in $hosts) {
        $parent = Split-Path -Parent $h.ConfigPath
        $detected = $false
        try {
            $detected = (Test-Path -LiteralPath $h.ConfigPath -ErrorAction SilentlyContinue) -or ($parent -and (Test-Path -LiteralPath $parent -ErrorAction SilentlyContinue))
        } catch { $detected = $false }
        $h.Detected = $detected
    }
    return $hosts
}

function New-Brush([string]$hex) {
    return (New-Object System.Windows.Media.BrushConverter).ConvertFromString($hex)
}

# ---- Modern WPF XAML Definition ----
[xml]$xaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="TIA Portal Openness MCP — Setup"
        Width="960" Height="740"
        MinWidth="900" MinHeight="680"
        WindowStartupLocation="CenterScreen"
        Background="#F1F5F9"
        FontFamily="Segoe UI">

    <Window.Resources>
        <!-- Primary Teal Button -->
        <Style x:Key="PrimaryBtn" TargetType="Button">
            <Setter Property="Background" Value="#0D9488"/>
            <Setter Property="Foreground" Value="White"/>
            <Setter Property="FontWeight" Value="SemiBold"/>
            <Setter Property="FontSize" Value="13.5"/>
            <Setter Property="Padding" Value="20,10"/>
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="BorderThickness" Value="0"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="Button">
                        <Border x:Name="Bd" Background="{TemplateBinding Background}" CornerRadius="8" Padding="{TemplateBinding Padding}">
                            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#0F766E"/>
                            </Trigger>
                            <Trigger Property="IsPressed" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#115E59"/>
                            </Trigger>
                            <Trigger Property="IsEnabled" Value="False">
                                <Setter TargetName="Bd" Property="Background" Value="#94A3B8"/>
                                <Setter Property="Cursor" Value="Arrow"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <!-- Secondary White Outline Button -->
        <Style x:Key="SecondaryBtn" TargetType="Button">
            <Setter Property="Background" Value="White"/>
            <Setter Property="Foreground" Value="#0F172A"/>
            <Setter Property="FontWeight" Value="SemiBold"/>
            <Setter Property="FontSize" Value="12.5"/>
            <Setter Property="Padding" Value="14,8"/>
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="BorderBrush" Value="#CBD5E1"/>
            <Setter Property="BorderThickness" Value="1"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="Button">
                        <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="8" Padding="{TemplateBinding Padding}">
                            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#F8FAFC"/>
                                <Setter TargetName="Bd" Property="BorderBrush" Value="#94A3B8"/>
                            </Trigger>
                            <Trigger Property="IsEnabled" Value="False">
                                <Setter Property="Opacity" Value="0.5"/>
                                <Setter Property="Cursor" Value="Arrow"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <!-- Sidebar Step Button -->
        <Style x:Key="StepBtn" TargetType="Button">
            <Setter Property="Background" Value="Transparent"/>
            <Setter Property="Foreground" Value="#CBD5E1"/>
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="HorizontalContentAlignment" Value="Left"/>
            <Setter Property="Margin" Value="0,0,0,6"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="Button">
                        <Border x:Name="Bd" Background="{TemplateBinding Background}" CornerRadius="10" Padding="12,10">
                            <ContentPresenter HorizontalAlignment="Left" VerticalAlignment="Center"/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#1E293B"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <!-- Language Pill Toggle -->
        <Style x:Key="LangBtn" TargetType="ToggleButton">
            <Setter Property="Background" Value="Transparent"/>
            <Setter Property="Foreground" Value="#94A3B8"/>
            <Setter Property="FontWeight" Value="SemiBold"/>
            <Setter Property="FontSize" Value="11.5"/>
            <Setter Property="Padding" Value="12,5"/>
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="ToggleButton">
                        <Border x:Name="Bd" Background="{TemplateBinding Background}" CornerRadius="6" Padding="{TemplateBinding Padding}">
                            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsChecked" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#0D9488"/>
                                <Setter Property="Foreground" Value="White"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <!-- White Card Border -->
        <Style x:Key="Card" TargetType="Border">
            <Setter Property="Background" Value="White"/>
            <Setter Property="CornerRadius" Value="12"/>
            <Setter Property="BorderBrush" Value="#E2E8F0"/>
            <Setter Property="BorderThickness" Value="1"/>
            <Setter Property="Padding" Value="18,14"/>
        </Style>

        <!-- Version Toggle Card -->
        <Style x:Key="VerCard" TargetType="ToggleButton">
            <Setter Property="Background" Value="#F8FAFC"/>
            <Setter Property="BorderBrush" Value="#CBD5E1"/>
            <Setter Property="BorderThickness" Value="1.5"/>
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Padding" Value="12,10"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="ToggleButton">
                        <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="10" Padding="{TemplateBinding Padding}">
                            <ContentPresenter/>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Bd" Property="BorderBrush" Value="#0D9488"/>
                            </Trigger>
                            <Trigger Property="IsChecked" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#F0FDFA"/>
                                <Setter TargetName="Bd" Property="BorderBrush" Value="#0D9488"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <!-- Permission Cards (Green / Amber / Red) -->
        <Style x:Key="PermCardGreen" TargetType="RadioButton">
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Margin" Value="0,0,0,12"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="RadioButton">
                        <Border x:Name="Bd" Background="White" BorderBrush="#E2E8F0" BorderThickness="2" CornerRadius="12" Padding="18,14">
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="Auto"/>
                                    <ColumnDefinition Width="*"/>
                                </Grid.ColumnDefinitions>
                                <Border x:Name="DotOuter" Width="22" Height="22" CornerRadius="11" BorderBrush="#CBD5E1" BorderThickness="2" Background="White" VerticalAlignment="Top" Margin="0,3,14,0">
                                    <Ellipse x:Name="DotInner" Width="10" Height="10" Fill="#16A34A" Visibility="Collapsed"/>
                                </Border>
                                <ContentPresenter Grid.Column="1"/>
                            </Grid>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Bd" Property="BorderBrush" Value="#86EFAC"/>
                            </Trigger>
                            <Trigger Property="IsChecked" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#F0FDF4"/>
                                <Setter TargetName="Bd" Property="BorderBrush" Value="#16A34A"/>
                                <Setter TargetName="DotOuter" Property="BorderBrush" Value="#16A34A"/>
                                <Setter TargetName="DotInner" Property="Visibility" Value="Visible"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <Style x:Key="PermCardAmber" TargetType="RadioButton">
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Margin" Value="0,0,0,12"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="RadioButton">
                        <Border x:Name="Bd" Background="White" BorderBrush="#E2E8F0" BorderThickness="2" CornerRadius="12" Padding="18,14">
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="Auto"/>
                                    <ColumnDefinition Width="*"/>
                                </Grid.ColumnDefinitions>
                                <Border x:Name="DotOuter" Width="22" Height="22" CornerRadius="11" BorderBrush="#CBD5E1" BorderThickness="2" Background="White" VerticalAlignment="Top" Margin="0,3,14,0">
                                    <Ellipse x:Name="DotInner" Width="10" Height="10" Fill="#D97706" Visibility="Collapsed"/>
                                </Border>
                                <ContentPresenter Grid.Column="1"/>
                            </Grid>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Bd" Property="BorderBrush" Value="#FCD34D"/>
                            </Trigger>
                            <Trigger Property="IsChecked" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#FFFBEB"/>
                                <Setter TargetName="Bd" Property="BorderBrush" Value="#D97706"/>
                                <Setter TargetName="DotOuter" Property="BorderBrush" Value="#D97706"/>
                                <Setter TargetName="DotInner" Property="Visibility" Value="Visible"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <Style x:Key="PermCardRed" TargetType="RadioButton">
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Margin" Value="0,0,0,4"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="RadioButton">
                        <Border x:Name="Bd" Background="White" BorderBrush="#E2E8F0" BorderThickness="2" CornerRadius="12" Padding="18,14">
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="Auto"/>
                                    <ColumnDefinition Width="*"/>
                                </Grid.ColumnDefinitions>
                                <Border x:Name="DotOuter" Width="22" Height="22" CornerRadius="11" BorderBrush="#CBD5E1" BorderThickness="2" Background="White" VerticalAlignment="Top" Margin="0,3,14,0">
                                    <Ellipse x:Name="DotInner" Width="10" Height="10" Fill="#DC2626" Visibility="Collapsed"/>
                                </Border>
                                <ContentPresenter Grid.Column="1"/>
                            </Grid>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Bd" Property="BorderBrush" Value="#FCA5A5"/>
                            </Trigger>
                            <Trigger Property="IsChecked" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#FEF2F2"/>
                                <Setter TargetName="Bd" Property="BorderBrush" Value="#DC2626"/>
                                <Setter TargetName="DotOuter" Property="BorderBrush" Value="#DC2626"/>
                                <Setter TargetName="DotInner" Property="Visibility" Value="Visible"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <!-- AI Client App Card -->
        <Style x:Key="AppCard" TargetType="ToggleButton">
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Margin" Value="0,0,10,10"/>
            <Setter Property="HorizontalContentAlignment" Value="Stretch"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="ToggleButton">
                        <Border x:Name="Bd" Background="White" BorderBrush="#E2E8F0" BorderThickness="1.5" CornerRadius="10" Padding="12,10">
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="Auto"/>
                                    <ColumnDefinition Width="*"/>
                                </Grid.ColumnDefinitions>
                                <Border x:Name="ChkBox" Width="18" Height="18" CornerRadius="5" BorderBrush="#CBD5E1" BorderThickness="1.5" Background="White" Margin="0,0,10,0" VerticalAlignment="Center">
                                    <Path x:Name="ChkMark" Data="M 3 8 L 7 12 L 13 4" Stroke="White" StrokeThickness="2.2" StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round" Visibility="Collapsed" Margin="0,0,0,1"/>
                                </Border>
                                <ContentPresenter Grid.Column="1" VerticalAlignment="Center"/>
                            </Grid>
                        </Border>
                        <ControlTemplate.Triggers>
                            <Trigger Property="IsMouseOver" Value="True">
                                <Setter TargetName="Bd" Property="BorderBrush" Value="#5EEAD4"/>
                            </Trigger>
                            <Trigger Property="IsChecked" Value="True">
                                <Setter TargetName="Bd" Property="Background" Value="#F0FDFA"/>
                                <Setter TargetName="Bd" Property="BorderBrush" Value="#0D9488"/>
                                <Setter TargetName="ChkBox" Property="Background" Value="#0D9488"/>
                                <Setter TargetName="ChkBox" Property="BorderBrush" Value="#0D9488"/>
                                <Setter TargetName="ChkMark" Property="Visibility" Value="Visible"/>
                            </Trigger>
                        </ControlTemplate.Triggers>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>

        <!-- Small Link Button -->
        <Style x:Key="LinkBtn" TargetType="Button">
            <Setter Property="Background" Value="Transparent"/>
            <Setter Property="Foreground" Value="#0D9488"/>
            <Setter Property="BorderThickness" Value="0"/>
            <Setter Property="FontSize" Value="12"/>
            <Setter Property="FontWeight" Value="SemiBold"/>
            <Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Padding" Value="0"/>
            <Setter Property="Template">
                <Setter.Value>
                    <ControlTemplate TargetType="Button">
                        <TextBlock Text="{TemplateBinding Content}" Foreground="{TemplateBinding Foreground}" TextDecorations="Underline"/>
                    </ControlTemplate>
                </Setter.Value>
            </Setter>
        </Style>
    </Window.Resources>

    <Grid>
        <Grid.ColumnDefinitions>
            <ColumnDefinition Width="232"/>
            <ColumnDefinition Width="*"/>
        </Grid.ColumnDefinitions>

        <!-- LEFT NAVY SIDEBAR -->
        <Border Grid.Column="0" Background="#0F172A">
            <DockPanel LastChildFill="True" Margin="16,22,16,18">
                <!-- Brand Header -->
                <StackPanel DockPanel.Dock="Top" Margin="4,0,4,26">
                    <StackPanel Orientation="Horizontal" Margin="0,0,0,6">
                        <Border Width="34" Height="34" CornerRadius="9" Background="#0D9488" Margin="0,0,10,0">
                            <Path Data="M 10 10 H 18 V 14 H 14 V 18 H 10 Z M 20 10 H 24 V 24 H 10 V 20 H 20 Z" Fill="White" Stretch="Uniform" Margin="7"/>
                        </Border>
                        <StackPanel VerticalAlignment="Center">
                            <TextBlock Text="TIA Portal MCP" Foreground="White" FontSize="15.5" FontWeight="Bold"/>
                            <TextBlock x:Name="TxtBrandSub" Text="Configurador Visual" Foreground="#94A3B8" FontSize="11"/>
                        </StackPanel>
                    </StackPanel>
                    <Border Background="#1E293B" CornerRadius="6" Padding="8,4" HorizontalAlignment="Left" Margin="0,8,0,0">
                        <TextBlock Text="v2.8.3  ·  MIT  ·  V19 / V20 / V21" Foreground="#5EEAD4" FontSize="10.5" FontWeight="SemiBold"/>
                    </Border>
                </StackPanel>

                <!-- Language Switcher at Bottom -->
                <StackPanel DockPanel.Dock="Bottom" Margin="2,12,2,0">
                    <TextBlock x:Name="TxtSidebarLang" Text="Idioma / Language" Foreground="#64748B" FontSize="10.5" Margin="2,0,0,6"/>
                    <Border Background="#1E293B" CornerRadius="8" Padding="3">
                        <Grid>
                            <Grid.ColumnDefinitions>
                                <ColumnDefinition Width="*"/>
                                <ColumnDefinition Width="*"/>
                            </Grid.ColumnDefinitions>
                            <ToggleButton x:Name="BtnLangEs" Grid.Column="0" Style="{StaticResource LangBtn}" Content="Español"/>
                            <ToggleButton x:Name="BtnLangEn" Grid.Column="1" Style="{StaticResource LangBtn}" Content="English"/>
                        </Grid>
                    </Border>
                </StackPanel>

                <!-- 4 Step Navigation Pills -->
                <StackPanel VerticalAlignment="Top">
                    <Button x:Name="NavStep1" Style="{StaticResource StepBtn}">
                        <StackPanel Orientation="Horizontal">
                            <Border x:Name="Badge1" Width="24" Height="24" CornerRadius="12" Background="#0D9488" Margin="0,0,10,0">
                                <TextBlock Text="1" Foreground="White" FontWeight="Bold" FontSize="12" HorizontalAlignment="Center" VerticalAlignment="Center"/>
                            </Border>
                            <TextBlock x:Name="NavText1" Text="Tu equipo" FontSize="13" FontWeight="SemiBold" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                    <Button x:Name="NavStep2" Style="{StaticResource StepBtn}">
                        <StackPanel Orientation="Horizontal">
                            <Border x:Name="Badge2" Width="24" Height="24" CornerRadius="12" Background="#334155" Margin="0,0,10,0">
                                <TextBlock Text="2" Foreground="White" FontWeight="Bold" FontSize="12" HorizontalAlignment="Center" VerticalAlignment="Center"/>
                            </Border>
                            <TextBlock x:Name="NavText2" Text="Permisos IA" FontSize="13" FontWeight="SemiBold" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                    <Button x:Name="NavStep3" Style="{StaticResource StepBtn}">
                        <StackPanel Orientation="Horizontal">
                            <Border x:Name="Badge3" Width="24" Height="24" CornerRadius="12" Background="#334155" Margin="0,0,10,0">
                                <TextBlock Text="3" Foreground="White" FontWeight="Bold" FontSize="12" HorizontalAlignment="Center" VerticalAlignment="Center"/>
                            </Border>
                            <TextBlock x:Name="NavText3" Text="Aplicaciones" FontSize="13" FontWeight="SemiBold" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                    <Button x:Name="NavStep4" Style="{StaticResource StepBtn}">
                        <StackPanel Orientation="Horizontal">
                            <Border x:Name="Badge4" Width="24" Height="24" CornerRadius="12" Background="#334155" Margin="0,0,10,0">
                                <TextBlock Text="4" Foreground="White" FontWeight="Bold" FontSize="12" HorizontalAlignment="Center" VerticalAlignment="Center"/>
                            </Border>
                            <TextBlock x:Name="NavText4" Text="Aplicar y listo" FontSize="13" FontWeight="SemiBold" VerticalAlignment="Center"/>
                        </StackPanel>
                    </Button>
                </StackPanel>
            </DockPanel>
        </Border>

        <!-- RIGHT MAIN CONTENT AREA -->
        <DockPanel Grid.Column="1" LastChildFill="True">
            <!-- Bottom Navigation Footer -->
            <Border DockPanel.Dock="Bottom" Background="White" BorderBrush="#E2E8F0" BorderThickness="0,1,0,0" Padding="28,14">
                <Grid>
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="Auto"/>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="Auto"/>
                    </Grid.ColumnDefinitions>
                    <Button x:Name="BtnBack" Grid.Column="0" Style="{StaticResource SecondaryBtn}" Content="Atrás" MinWidth="106"/>
                    <TextBlock x:Name="TxtStepIndicator" Grid.Column="1" HorizontalAlignment="Center" VerticalAlignment="Center" Foreground="#64748B" FontSize="12"/>
                    <Button x:Name="BtnNext" Grid.Column="2" Style="{StaticResource PrimaryBtn}" Content="Continuar" MinWidth="148"/>
                </Grid>
            </Border>

            <!-- Active Step Pages -->
            <ScrollViewer VerticalScrollBarVisibility="Auto" Padding="32,26,32,20">
                <Grid>
                    <!-- ================= STEP 1: TU EQUIPO ================= -->
                    <StackPanel x:Name="Page1" Visibility="Visible">
                        <TextBlock x:Name="S1Title" FontSize="23" FontWeight="Bold" Foreground="#0F172A" Margin="0,0,0,6"/>
                        <TextBlock x:Name="S1Desc" FontSize="13" Foreground="#475569" TextWrapping="Wrap" Margin="0,0,0,20"/>

                        <!-- Card 1: TIA Portal Versions -->
                        <Border Style="{StaticResource Card}" Margin="0,0,0,14">
                            <StackPanel>
                                <Grid Margin="0,0,0,12">
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width="*"/>
                                        <ColumnDefinition Width="Auto"/>
                                    </Grid.ColumnDefinitions>
                                    <StackPanel>
                                        <TextBlock x:Name="S1TiaHeading" FontSize="14.5" FontWeight="SemiBold" Foreground="#0F172A"/>
                                        <TextBlock x:Name="S1TiaSub" FontSize="12" Foreground="#64748B" Margin="0,2,0,0"/>
                                    </StackPanel>
                                    <Border x:Name="PillTia" Grid.Column="1" CornerRadius="12" Padding="10,4" VerticalAlignment="Center" Background="#DCFCE7">
                                        <TextBlock x:Name="PillTiaText" FontSize="11.5" FontWeight="SemiBold" Foreground="#166534"/>
                                    </Border>
                                </Grid>

                                <UniformGrid Columns="3" Margin="0,0,0,12">
                                    <ToggleButton x:Name="BtnVer21" Style="{StaticResource VerCard}" Margin="0,0,8,0">
                                        <StackPanel>
                                            <TextBlock Text="TIA Portal V21" FontSize="13.5" FontWeight="Bold" Foreground="#0F172A"/>
                                            <TextBlock x:Name="TxtVer21State" FontSize="11.5" Foreground="#64748B" Margin="0,3,0,0"/>
                                        </StackPanel>
                                    </ToggleButton>
                                    <ToggleButton x:Name="BtnVer20" Style="{StaticResource VerCard}" Margin="4,0,4,0">
                                        <StackPanel>
                                            <TextBlock Text="TIA Portal V20" FontSize="13.5" FontWeight="Bold" Foreground="#0F172A"/>
                                            <TextBlock x:Name="TxtVer20State" FontSize="11.5" Foreground="#64748B" Margin="0,3,0,0"/>
                                        </StackPanel>
                                    </ToggleButton>
                                    <ToggleButton x:Name="BtnVer19" Style="{StaticResource VerCard}" Margin="8,0,0,0">
                                        <StackPanel>
                                            <TextBlock Text="TIA Portal V19" FontSize="13.5" FontWeight="Bold" Foreground="#0F172A"/>
                                            <TextBlock x:Name="TxtVer19State" FontSize="11.5" Foreground="#64748B" Margin="0,3,0,0"/>
                                        </StackPanel>
                                    </ToggleButton>
                                </UniformGrid>

                                <CheckBox x:Name="ChkSideBySide" FontSize="12.5" Foreground="#334155"/>
                            </StackPanel>
                        </Border>

                        <!-- Card 2: Compiled Engine -->
                        <Border Style="{StaticResource Card}" Margin="0,0,0,14">
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="*"/>
                                    <ColumnDefinition Width="Auto"/>
                                </Grid.ColumnDefinitions>
                                <StackPanel VerticalAlignment="Center" Margin="0,0,14,0">
                                    <TextBlock x:Name="S1EngineHeading" FontSize="14.5" FontWeight="SemiBold" Foreground="#0F172A"/>
                                    <TextBlock x:Name="S1EngineSub" FontSize="12" Foreground="#64748B" TextWrapping="Wrap" Margin="0,2,0,0"/>
                                </StackPanel>
                                <StackPanel Grid.Column="1" Orientation="Horizontal" VerticalAlignment="Center">
                                    <Border x:Name="PillEngine" CornerRadius="12" Padding="10,4" VerticalAlignment="Center" Margin="0,0,10,0">
                                        <TextBlock x:Name="PillEngineText" FontSize="11.5" FontWeight="SemiBold"/>
                                    </Border>
                                    <Button x:Name="BtnBuildOneClick" Style="{StaticResource SecondaryBtn}" MinWidth="136"/>
                                </StackPanel>
                            </Grid>
                        </Border>

                        <!-- Card 3: Windows Openness Permission -->
                        <Border Style="{StaticResource Card}" Margin="0,0,0,14">
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="*"/>
                                    <ColumnDefinition Width="Auto"/>
                                </Grid.ColumnDefinitions>
                                <StackPanel VerticalAlignment="Center" Margin="0,0,14,0">
                                    <TextBlock x:Name="S1GroupHeading" FontSize="14.5" FontWeight="SemiBold" Foreground="#0F172A"/>
                                    <TextBlock x:Name="S1GroupSub" FontSize="12" Foreground="#64748B" TextWrapping="Wrap" Margin="0,2,0,0"/>
                                </StackPanel>
                                <StackPanel Grid.Column="1" Orientation="Horizontal" VerticalAlignment="Center">
                                    <Border x:Name="PillGroup" CornerRadius="12" Padding="10,4" VerticalAlignment="Center" Margin="0,0,10,0">
                                        <TextBlock x:Name="PillGroupText" FontSize="11.5" FontWeight="SemiBold"/>
                                    </Border>
                                    <Button x:Name="BtnFixGroup" Style="{StaticResource SecondaryBtn}" MinWidth="136"/>
                                </StackPanel>
                            </Grid>
                        </Border>

                        <!-- Progress + Doctor Row -->
                        <ProgressBar x:Name="ProgStep1" Height="6" IsIndeterminate="True" Foreground="#0D9488" Background="#E2E8F0" Visibility="Collapsed" Margin="0,0,0,10"/>
                        <TextBlock x:Name="TxtStep1Status" FontSize="12" Foreground="#475569" TextWrapping="Wrap" Margin="0,0,0,8"/>
                        <StackPanel Orientation="Horizontal">
                            <Button x:Name="BtnDoctor" Style="{StaticResource SecondaryBtn}" Margin="0,0,10,0"/>
                            <Button x:Name="BtnRefresh" Style="{StaticResource SecondaryBtn}"/>
                        </StackPanel>
                    </StackPanel>

                    <!-- ================= STEP 2: PERMISOS IA ================= -->
                    <StackPanel x:Name="Page2" Visibility="Collapsed">
                        <TextBlock x:Name="S2Title" FontSize="23" FontWeight="Bold" Foreground="#0F172A" Margin="0,0,0,6"/>
                        <TextBlock x:Name="S2Desc" FontSize="13" Foreground="#475569" TextWrapping="Wrap" Margin="0,0,0,22"/>

                        <RadioButton x:Name="RbTier0" GroupName="SafetyTier" Style="{StaticResource PermCardGreen}" IsChecked="True">
                            <StackPanel>
                                <StackPanel Orientation="Horizontal" Margin="0,0,0,4">
                                    <TextBlock x:Name="RbTier0Title" FontSize="15.5" FontWeight="Bold" Foreground="#14532D"/>
                                    <Border Background="#DCFCE7" CornerRadius="10" Padding="8,2" Margin="10,0,0,0" VerticalAlignment="Center">
                                        <TextBlock x:Name="RbTier0Badge" FontSize="10.5" FontWeight="Bold" Foreground="#15803D"/>
                                    </Border>
                                </StackPanel>
                                <TextBlock x:Name="RbTier0Desc" FontSize="12.5" Foreground="#475569" TextWrapping="Wrap" LineHeight="19"/>
                            </StackPanel>
                        </RadioButton>

                        <RadioButton x:Name="RbTier1" GroupName="SafetyTier" Style="{StaticResource PermCardAmber}">
                            <StackPanel>
                                <StackPanel Orientation="Horizontal" Margin="0,0,0,4">
                                    <TextBlock x:Name="RbTier1Title" FontSize="15.5" FontWeight="Bold" Foreground="#78350F"/>
                                    <Border Background="#FEF3C7" CornerRadius="10" Padding="8,2" Margin="10,0,0,0" VerticalAlignment="Center">
                                        <TextBlock x:Name="RbTier1Badge" FontSize="10.5" FontWeight="Bold" Foreground="#B45309"/>
                                    </Border>
                                </StackPanel>
                                <TextBlock x:Name="RbTier1Desc" FontSize="12.5" Foreground="#475569" TextWrapping="Wrap" LineHeight="19"/>
                            </StackPanel>
                        </RadioButton>

                        <RadioButton x:Name="RbTier2" GroupName="SafetyTier" Style="{StaticResource PermCardRed}">
                            <StackPanel>
                                <StackPanel Orientation="Horizontal" Margin="0,0,0,4">
                                    <TextBlock x:Name="RbTier2Title" FontSize="15.5" FontWeight="Bold" Foreground="#7F1D1D"/>
                                    <Border Background="#FEE2E2" CornerRadius="10" Padding="8,2" Margin="10,0,0,0" VerticalAlignment="Center">
                                        <TextBlock x:Name="RbTier2Badge" FontSize="10.5" FontWeight="Bold" Foreground="#B91C1C"/>
                                    </Border>
                                </StackPanel>
                                <TextBlock x:Name="RbTier2Desc" FontSize="12.5" Foreground="#475569" TextWrapping="Wrap" LineHeight="19"/>
                            </StackPanel>
                        </RadioButton>

                        <Border Background="#E0F2FE" BorderBrush="#BAE6FD" BorderThickness="1" CornerRadius="10" Padding="14,10" Margin="0,16,0,0">
                            <TextBlock x:Name="S2Note" FontSize="12" Foreground="#0369A1" TextWrapping="Wrap"/>
                        </Border>
                    </StackPanel>

                    <!-- ================= STEP 3: APLICACIONES ================= -->
                    <StackPanel x:Name="Page3" Visibility="Collapsed">
                        <TextBlock x:Name="S3Title" FontSize="23" FontWeight="Bold" Foreground="#0F172A" Margin="0,0,0,6"/>
                        <TextBlock x:Name="S3Desc" FontSize="13" Foreground="#475569" TextWrapping="Wrap" Margin="0,0,0,14"/>

                        <StackPanel Orientation="Horizontal" Margin="0,0,0,12">
                            <Button x:Name="BtnSelDetected" Style="{StaticResource LinkBtn}" Margin="0,0,18,0"/>
                            <Button x:Name="BtnSelAll" Style="{StaticResource LinkBtn}" Margin="0,0,18,0"/>
                            <Button x:Name="BtnSelNone" Style="{StaticResource LinkBtn}"/>
                        </StackPanel>

                        <UniformGrid x:Name="HostsGrid" Columns="2" Margin="0,0,-10,8"/>

                        <!-- Collapsible Advanced Options -->
                        <Border Style="{StaticResource Card}" Padding="14,10" Margin="0,8,0,0">
                            <Expander x:Name="ExpAdvanced" IsExpanded="False" Foreground="#0F172A" FontWeight="SemiBold" FontSize="13">
                                <StackPanel Margin="4,12,4,4">
                                    <Grid Margin="0,0,0,10">
                                        <Grid.ColumnDefinitions>
                                            <ColumnDefinition Width="170"/>
                                            <ColumnDefinition Width="*"/>
                                        </Grid.ColumnDefinitions>
                                        <TextBlock x:Name="LblAdvLang" VerticalAlignment="Center" FontWeight="Normal" FontSize="12.5" Foreground="#334155"/>
                                        <ComboBox x:Name="CmbSrvLang" Grid.Column="1" Height="28" FontWeight="Normal" FontSize="12.5" MaxWidth="220" HorizontalAlignment="Left"/>
                                    </Grid>
                                    <Grid Margin="0,0,0,10">
                                        <Grid.ColumnDefinitions>
                                            <ColumnDefinition Width="170"/>
                                            <ColumnDefinition Width="*"/>
                                        </Grid.ColumnDefinitions>
                                        <TextBlock x:Name="LblAdvProfile" VerticalAlignment="Center" FontWeight="Normal" FontSize="12.5" Foreground="#334155"/>
                                        <ComboBox x:Name="CmbProfile" Grid.Column="1" Height="28" FontWeight="Normal" FontSize="12.5" MaxWidth="260" HorizontalAlignment="Left"/>
                                    </Grid>
                                    <Grid Margin="0,0,0,10">
                                        <Grid.ColumnDefinitions>
                                            <ColumnDefinition Width="170"/>
                                            <ColumnDefinition Width="150"/>
                                            <ColumnDefinition Width="*"/>
                                            <ColumnDefinition Width="Auto"/>
                                        </Grid.ColumnDefinitions>
                                        <TextBlock x:Name="LblAdvAudit" VerticalAlignment="Center" FontWeight="Normal" FontSize="12.5" Foreground="#334155"/>
                                        <ComboBox x:Name="CmbAudit" Grid.Column="1" Height="28" FontWeight="Normal" FontSize="12.5" Margin="0,0,8,0"/>
                                        <TextBox x:Name="TxtAuditPath" Grid.Column="2" Height="28" VerticalContentAlignment="Center" FontWeight="Normal" FontSize="12" Padding="6,0" IsEnabled="False"/>
                                        <Button x:Name="BtnAuditBrowse" Grid.Column="3" Style="{StaticResource SecondaryBtn}" Content="..." Padding="10,4" Margin="6,0,0,0" IsEnabled="False"/>
                                    </Grid>
                                    <CheckBox x:Name="ChkS7Plus" FontWeight="Normal" FontSize="12" Foreground="#475569" Margin="0,4,0,0"/>
                                </StackPanel>
                            </Expander>
                        </Border>
                    </StackPanel>

                    <!-- ================= STEP 4: APLICAR Y LISTO ================= -->
                    <StackPanel x:Name="Page4" Visibility="Collapsed">
                        <TextBlock x:Name="S4Title" FontSize="23" FontWeight="Bold" Foreground="#0F172A" Margin="0,0,0,4"/>
                        <TextBlock x:Name="S4Desc" FontSize="13" Foreground="#475569" TextWrapping="Wrap" Margin="0,0,0,12"/>

                        <!-- Summary Card -->
                        <Border Style="{StaticResource Card}" Padding="16,12" Margin="0,0,0,12">
                            <StackPanel>
                                <TextBlock x:Name="S4SumHeading" FontSize="13.5" FontWeight="Bold" Foreground="#0F172A" Margin="0,0,0,8"/>
                                <Grid Margin="0,0,0,6">
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width="150"/>
                                        <ColumnDefinition Width="*"/>
                                    </Grid.ColumnDefinitions>
                                    <TextBlock x:Name="S4SumVerLbl" FontSize="12.5" Foreground="#64748B"/>
                                    <TextBlock x:Name="S4SumVerVal" Grid.Column="1" FontSize="12.5" FontWeight="SemiBold" Foreground="#0F172A" TextWrapping="Wrap"/>
                                </Grid>
                                <Grid Margin="0,0,0,6">
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width="150"/>
                                        <ColumnDefinition Width="*"/>
                                    </Grid.ColumnDefinitions>
                                    <TextBlock x:Name="S4SumPermLbl" FontSize="12.5" Foreground="#64748B" VerticalAlignment="Center"/>
                                    <Border x:Name="S4SumPermPill" Grid.Column="1" CornerRadius="10" Padding="10,3" HorizontalAlignment="Left">
                                        <TextBlock x:Name="S4SumPermVal" FontSize="12" FontWeight="SemiBold"/>
                                    </Border>
                                </Grid>
                                <Grid>
                                    <Grid.ColumnDefinitions>
                                        <ColumnDefinition Width="150"/>
                                        <ColumnDefinition Width="*"/>
                                    </Grid.ColumnDefinitions>
                                    <TextBlock x:Name="S4SumAppsLbl" FontSize="12.5" Foreground="#64748B"/>
                                    <TextBlock x:Name="S4SumAppsVal" Grid.Column="1" FontSize="12.5" FontWeight="SemiBold" Foreground="#0F172A" TextWrapping="Wrap"/>
                                </Grid>
                            </StackPanel>
                        </Border>

                        <!-- Action Buttons Row -->
                        <StackPanel Orientation="Horizontal" Margin="0,0,0,10">
                            <Button x:Name="BtnApply" Style="{StaticResource PrimaryBtn}" MinWidth="220" Margin="0,0,12,0"/>
                            <Button x:Name="BtnCopySnippet" Style="{StaticResource SecondaryBtn}" MinWidth="210"/>
                        </StackPanel>

                        <ProgressBar x:Name="ProgStep4" Height="6" IsIndeterminate="True" Foreground="#0D9488" Background="#E2E8F0" Visibility="Collapsed" Margin="0,0,0,6"/>
                        <TextBlock x:Name="TxtStep4Status" FontSize="12.5" FontWeight="SemiBold" Foreground="#0F766E" TextWrapping="Wrap" Margin="0,0,0,10"/>

                        <!-- Quick Start Next Steps Card -->
                        <Border x:Name="CardNextSteps" Background="#F0FDFA" BorderBrush="#99F6E4" BorderThickness="1" CornerRadius="12" Padding="16,12" Margin="0,0,0,10">
                            <StackPanel>
                                <TextBlock x:Name="S4NextHeading" FontSize="14.5" FontWeight="Bold" Foreground="#115E59" Margin="0,0,0,6"/>
                                <TextBlock x:Name="S4Next1" FontSize="12.5" Foreground="#134E4A" Margin="0,0,0,3" TextWrapping="Wrap"/>
                                <TextBlock x:Name="S4Next2" FontSize="12.5" Foreground="#134E4A" Margin="0,0,0,3" TextWrapping="Wrap"/>
                                <TextBlock x:Name="S4Next3" FontSize="12.5" Foreground="#134E4A" Margin="0,0,0,6" TextWrapping="Wrap"/>
                                <Border Background="White" BorderBrush="#CCFBF1" BorderThickness="1" CornerRadius="8" Padding="12,7" Margin="0,0,0,8">
                                    <TextBlock x:Name="S4PromptSample" FontSize="12" FontStyle="Italic" Foreground="#0F172A" TextWrapping="Wrap"/>
                                </Border>
                                <Button x:Name="BtnCopyPrompt" Style="{StaticResource SecondaryBtn}" HorizontalAlignment="Left"/>
                            </StackPanel>
                        </Border>

                        <!-- Collapsible Technical Log -->
                        <Border Style="{StaticResource Card}" Padding="14,8">
                            <Expander x:Name="ExpLog" IsExpanded="False" Foreground="#475569" FontWeight="SemiBold" FontSize="12.5">
                                <StackPanel Margin="0,10,0,0">
                                    <TextBox x:Name="TxtLog" Height="150" IsReadOnly="True" VerticalScrollBarVisibility="Auto"
                                             FontFamily="Consolas" FontSize="11.5" Background="#0F172A" Foreground="#E2E8F0"
                                             BorderThickness="0" Padding="10" TextWrapping="Wrap"/>
                                    <Button x:Name="BtnClearLog" Style="{StaticResource LinkBtn}" HorizontalAlignment="Right" Margin="0,6,0,0"/>
                                </StackPanel>
                            </Expander>
                        </Border>
                    </StackPanel>
                </Grid>
            </ScrollViewer>
        </DockPanel>
    </Grid>
</Window>
'@

$reader = New-Object System.Xml.XmlNodeReader $xaml
$window = [System.Windows.Markup.XamlReader]::Load($reader)

# Bind controls by name
$controls = @{}
foreach ($n in $xaml.SelectNodes("//*[@*[local-name()='Name']]")) {
    $name = $n.Attributes["x:Name"].Value
    $controls[$name] = $window.FindName($name)
}

# Create 10 Host App Cards dynamically inside HostsGrid
$script:KnownHosts = Get-KnownHosts
$script:HostButtons = @()
$appCardStyle = $window.FindResource("AppCard")
foreach ($h in $script:KnownHosts) {
    $tb = New-Object System.Windows.Controls.Primitives.ToggleButton
    $tb.Style = $appCardStyle
    $tb.Tag = $h
    $tb.IsChecked = [bool]$h.Detected

    $stack = New-Object System.Windows.Controls.StackPanel
    $topRow = New-Object System.Windows.Controls.StackPanel
    $topRow.Orientation = [System.Windows.Controls.Orientation]::Horizontal

    $lblName = New-Object System.Windows.Controls.TextBlock
    $lblName.Text = $h.Name
    $lblName.FontWeight = [System.Windows.FontWeights]::SemiBold
    $lblName.FontSize = 13
    $lblName.Foreground = New-Brush "#0F172A"
    [void]$topRow.Children.Add($lblName)

    $badgeFmt = New-Object System.Windows.Controls.Border
    $badgeFmt.Background = New-Brush "#F1F5F9"
    $badgeFmt.CornerRadius = New-Object System.Windows.CornerRadius(5)
    $badgeFmt.Padding = New-Object System.Windows.Thickness(6, 1, 6, 1)
    $badgeFmt.Margin = New-Object System.Windows.Thickness(7, 0, 0, 0)
    $badgeFmt.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    $lblFmt = New-Object System.Windows.Controls.TextBlock
    $lblFmt.Text = $h.Style
    $lblFmt.FontSize = 9.5
    $lblFmt.FontWeight = [System.Windows.FontWeights]::Bold
    $lblFmt.Foreground = New-Brush "#475569"
    $badgeFmt.Child = $lblFmt
    [void]$topRow.Children.Add($badgeFmt)

    $badgeDet = New-Object System.Windows.Controls.Border
    $badgeDet.CornerRadius = New-Object System.Windows.CornerRadius(5)
    $badgeDet.Padding = New-Object System.Windows.Thickness(6, 1, 6, 1)
    $badgeDet.Margin = New-Object System.Windows.Thickness(5, 0, 0, 0)
    $badgeDet.VerticalAlignment = [System.Windows.VerticalAlignment]::Center
    $lblDet = New-Object System.Windows.Controls.TextBlock
    $lblDet.FontSize = 9.5
    $lblDet.FontWeight = [System.Windows.FontWeights]::Bold
    if ($h.Detected) {
        $badgeDet.Background = New-Brush "#DCFCE7"
        $lblDet.Foreground = New-Brush "#15803D"
    } else {
        $badgeDet.Visibility = [System.Windows.Visibility]::Collapsed
    }
    $badgeDet.Child = $lblDet
    [void]$topRow.Children.Add($badgeDet)

    [void]$stack.Children.Add($topRow)

    $lblHint = New-Object System.Windows.Controls.TextBlock
    $lblHint.Text = $h.Hint
    $lblHint.FontSize = 10.5
    $lblHint.Foreground = New-Brush "#64748B"
    $lblHint.Margin = New-Object System.Windows.Thickness(0, 2, 0, 0)
    [void]$stack.Children.Add($lblHint)

    $tb.Content = $stack
    [void]$controls["HostsGrid"].Children.Add($tb)
    $script:HostButtons += @{ Button = $tb; DetLabel = $lblDet; Host = $h }
}

# ---- Helpers ----
$script:InstalledVersions = @()
$script:BuiltVersions = @()
$script:GroupOk = $false

function Append-Log([string]$text) {
    if ([string]::IsNullOrEmpty($text)) { return }
    $norm = $text -replace "`r?`n", [Environment]::NewLine
    if (-not $norm.EndsWith([Environment]::NewLine)) { $norm += [Environment]::NewLine }
    $controls["TxtLog"].AppendText($norm)
    $controls["TxtLog"].ScrollToEnd()
}

function Get-SelectedVersions {
    $list = New-Object System.Collections.Generic.List[string]
    if ($controls["BtnVer21"].IsChecked) { [void]$list.Add("21") }
    if ($controls["BtnVer20"].IsChecked) { [void]$list.Add("20") }
    if ($controls["BtnVer19"].IsChecked) { [void]$list.Add("19") }
    return @($list)
}

function Get-SelectedHosts {
    $list = New-Object System.Collections.Generic.List[string]
    foreach ($item in $script:HostButtons) {
        if ($item.Button.IsChecked) { [void]$list.Add($item.Host.Name) }
    }
    return @($list)
}

function Build-ConfigArgs([string]$ver, [string]$hostName, [bool]$forPrint) {
    $out = New-Object System.Collections.Generic.List[string]
    $out.Add("config")
    $out.Add("--tia-major-version")
    $out.Add($ver)
    if (-not $forPrint -and $hostName) {
        $out.Add("--host")
        $out.Add($hostName)
    }
    if ($forPrint) { $out.Add("--print") }
    if ($controls["ChkSideBySide"].IsChecked) { $out.Add("--versioned-name") }
    if ($controls["CmbProfile"].SelectedIndex -eq 1) { $out.Add("--full") }
    if ($controls["CmbSrvLang"].SelectedIndex -eq 0) {
        $out.Add("--lang"); $out.Add("es")
    } elseif ($controls["CmbSrvLang"].SelectedIndex -eq 1) {
        $out.Add("--lang"); $out.Add("en")
    }
    if ($controls["RbTier1"].IsChecked) {
        $out.Add("--allow-write")
    } elseif ($controls["RbTier2"].IsChecked) {
        $out.Add("--allow-write")
        $out.Add("--allow-plc-download")
    }
    if ($controls["CmbAudit"].SelectedIndex -eq 1 -and -not [string]::IsNullOrWhiteSpace($controls["TxtAuditPath"].Text)) {
        $out.Add("--audit-log")
        $out.Add($controls["TxtAuditPath"].Text.Trim())
    } elseif ($controls["CmbAudit"].SelectedIndex -eq 2) {
        $out.Add("--audit-log")
        $out.Add("off")
    }
    return @($out)
}

function Update-Summary {
    $vers = @(Get-SelectedVersions)
    if ($vers.Count -eq 0) {
        $controls["S4SumVerVal"].Text = T "None selected" "Ninguna seleccionada"
    } else {
        $vStr = ($vers | ForEach-Object { "TIA Portal V$_" }) -join ", "
        if ($controls["ChkSideBySide"].IsChecked) {
            $vStr += (T "  (side-by-side without conflicts)" "  (en paralelo sin conflicto)")
        }
        $controls["S4SumVerVal"].Text = $vStr
    }

    if ($controls["RbTier2"].IsChecked) {
        $controls["S4SumPermPill"].Background = New-Brush "#FEE2E2"
        $controls["S4SumPermVal"].Foreground = New-Brush "#B91C1C"
        $controls["S4SumPermVal"].Text = T "Live PLC Download (Test Bench Only)" "Descarga a PLC real (Solo laboratorio)"
    } elseif ($controls["RbTier1"].IsChecked) {
        $controls["S4SumPermPill"].Background = New-Brush "#FEF3C7"
        $controls["S4SumPermVal"].Foreground = New-Brush "#B45309"
        $controls["S4SumPermVal"].Text = T "Edit Local Project (Offline Only)" "Editar proyecto local (Offline)"
    } else {
        $controls["S4SumPermPill"].Background = New-Brush "#DCFCE7"
        $controls["S4SumPermVal"].Foreground = New-Brush "#15803D"
        $controls["S4SumPermVal"].Text = T "Safe Read-Only (Recommended)" "Solo consulta (Recomendado)"
    }

    $hosts = @(Get-SelectedHosts)
    $controls["S4SumAppsVal"].Text = if ($hosts.Count -gt 0) { $hosts -join ", " } else { T "None selected" "Ninguna seleccionada" }
}

function Set-Step([int]$step) {
    if ($step -lt 1) { $step = 1 }
    if ($step -gt 4) { $step = 4 }
    $script:CurrentStep = $step
    for ($i = 1; $i -le 4; $i++) {
        $controls["Page$i"].Visibility = if ($i -eq $step) { [System.Windows.Visibility]::Visible } else { [System.Windows.Visibility]::Collapsed }
        if ($i -eq $step) {
            $controls["NavStep$i"].Background = New-Brush "#1E293B"
            $controls["NavText$i"].Foreground = New-Brush "#FFFFFF"
            $controls["Badge$i"].Background = New-Brush "#0D9488"
        } elseif ($i -lt $step) {
            $controls["NavStep$i"].Background = [System.Windows.Media.Brushes]::Transparent
            $controls["NavText$i"].Foreground = New-Brush "#CBD5E1"
            $controls["Badge$i"].Background = New-Brush "#0F766E"
        } else {
            $controls["NavStep$i"].Background = [System.Windows.Media.Brushes]::Transparent
            $controls["NavText$i"].Foreground = New-Brush "#94A3B8"
            $controls["Badge$i"].Background = New-Brush "#334155"
        }
    }
    $controls["BtnBack"].IsEnabled = ($step -gt 1)
    if ($step -eq 4) {
        Update-Summary
        $controls["BtnNext"].Content = T "Close" "Cerrar"
    } else {
        $controls["BtnNext"].Content = T "Continue  >" "Continuar  >"
    }
    $controls["TxtStepIndicator"].Text = (T "Step $step of 4" "Paso $step de 4")
}

function Refresh-Status([bool]$autoSelect = $false) {
    $script:InstalledVersions = @(Get-InstalledTiaVersions)
    $built = New-Object System.Collections.Generic.List[string]
    foreach ($v in @("21", "20", "19")) {
        if (Get-BuiltEnginePath $v) { [void]$built.Add($v) }
    }
    $script:BuiltVersions = @($built)
    $script:GroupOk = Test-OpennessGroup

    if ($script:InstalledVersions.Count -gt 0) {
        $controls["PillTia"].Background = New-Brush "#DCFCE7"
        $controls["PillTiaText"].Foreground = New-Brush "#166534"
        $controls["PillTiaText"].Text = ($script:InstalledVersions | ForEach-Object { "V$_" }) -join ", "
    } else {
        $controls["PillTia"].Background = New-Brush "#FEE2E2"
        $controls["PillTiaText"].Foreground = New-Brush "#B91C1C"
        $controls["PillTiaText"].Text = T "Not found" "No detectado"
    }

    foreach ($v in @("21", "20", "19")) {
        $inst = $script:InstalledVersions -contains $v
        $isBuilt = $script:BuiltVersions -contains $v
        $lbl = $controls["TxtVer${v}State"]
        if ($isBuilt) {
            $lbl.Text = T "Ready to use" "Listo para usar"
            $lbl.Foreground = New-Brush "#15803D"
        } elseif ($inst) {
            $lbl.Text = T "Installed (needs build)" "Instalado (falta compilar)"
            $lbl.Foreground = New-Brush "#B45309"
        } else {
            $lbl.Text = T "Not installed" "No instalado"
            $lbl.Foreground = New-Brush "#94A3B8"
        }
    }

    if ($script:BuiltVersions.Count -gt 0) {
        $controls["PillEngine"].Background = New-Brush "#DCFCE7"
        $controls["PillEngineText"].Foreground = New-Brush "#166534"
        $controls["PillEngineText"].Text = T "Ready" "Listo"
        $controls["S1EngineSub"].Text = (T "Local engine built for: " "Motor local compilado para: ") + (($script:BuiltVersions | ForEach-Object { "V$_" }) -join ", ") + (T " (100% MIT)." " (100% MIT).")
        $controls["BtnBuildOneClick"].Content = T "Rebuild" "Recompilar"
    } else {
        $controls["PillEngine"].Background = New-Brush "#FEF3C7"
        $controls["PillEngineText"].Foreground = New-Brush "#B45309"
        $controls["PillEngineText"].Text = T "Not built" "Pendiente"
        $controls["S1EngineSub"].Text = T "Click once to build it safely from source on your PC (takes ~10s)." "Pulsa una vez para compilarlo de forma segura desde el código fuente (~10 s)."
        $controls["BtnBuildOneClick"].Content = T "Build now (1 click)" "Compilar ahora"
    }

    if ($script:GroupOk) {
        $controls["PillGroup"].Background = New-Brush "#DCFCE7"
        $controls["PillGroupText"].Foreground = New-Brush "#166534"
        $controls["PillGroupText"].Text = T "Active" "Activado"
        $controls["S1GroupSub"].Text = T "Your Windows user already belongs to 'Siemens TIA Openness'." "Tu usuario de Windows ya pertenece a 'Siemens TIA Openness'."
        $controls["BtnFixGroup"].Content = T "Recheck" "Recomprobar"
    } else {
        $controls["PillGroup"].Background = New-Brush "#FEF3C7"
        $controls["PillGroupText"].Foreground = New-Brush "#B45309"
        $controls["PillGroupText"].Text = T "Required" "Necesario"
        $controls["S1GroupSub"].Text = T "Windows requires this group so AI can talk to TIA Portal. Click to add (asks UAC)." "Windows exige este permiso para conectar con TIA Portal. Pulsa para añadirlo (pedirá UAC)."
        $controls["BtnFixGroup"].Content = T "Enable access" "Activar permiso"
    }

    if ($autoSelect) {
        $controls["BtnVer21"].IsChecked = if ($script:BuiltVersions.Count -gt 0) { $script:BuiltVersions -contains "21" } else { $script:InstalledVersions -contains "21" }
        $controls["BtnVer20"].IsChecked = if ($script:BuiltVersions.Count -gt 0) { $script:BuiltVersions -contains "20" } else { $script:InstalledVersions -contains "20" }
        $controls["BtnVer19"].IsChecked = if ($script:BuiltVersions.Count -gt 0) { $script:BuiltVersions -contains "19" } else { $script:InstalledVersions -contains "19" }
        $controls["ChkSideBySide"].IsChecked = (@(Get-SelectedVersions).Count -gt 1)
    }
    Update-Summary
}

function Apply-Language {
    $controls["BtnLangEs"].IsChecked = ($script:UiLang -eq "es")
    $controls["BtnLangEn"].IsChecked = ($script:UiLang -eq "en")

    $window.Title = T "TIA Portal Openness MCP — Setup Wizard" "TIA Portal Openness MCP — Asistente de Configuración"
    $controls["TxtBrandSub"].Text = T "Visual Setup Wizard" "Configurador Visual"
    $controls["TxtSidebarLang"].Text = T "Language" "Idioma"

    $controls["NavText1"].Text = T "Your PC" "Tu equipo"
    $controls["NavText2"].Text = T "AI Permissions" "Permisos IA"
    $controls["NavText3"].Text = T "AI Apps" "Aplicaciones"
    $controls["NavText4"].Text = T "Apply & Start" "Aplicar y listo"

    $controls["S1Title"].Text = T "Welcome — let's check your PC" "Bienvenido — comprobemos tu equipo"
    $controls["S1Desc"].Text = T "We automatically inspect TIA Portal, the local connection engine, and Windows permissions. No commands needed." "Detectamos automáticamente tu TIA Portal, el motor de conexión y los permisos de Windows. Sin escribir comandos."
    $controls["S1TiaHeading"].Text = T "Installed TIA Portal versions" "Versiones de TIA Portal detectadas"
    $controls["S1TiaSub"].Text = T "Select the version(s) you want to connect with AI." "Selecciona las versiones que quieres conectar con tu IA."
    $controls["ChkSideBySide"].Content = T "Keep multiple versions separated without conflicts (tia-portal-v19 / v20 / v21)" "Usar varias versiones a la vez sin conflictos (tia-portal-v19 / v20 / v21)"
    $controls["S1EngineHeading"].Text = T "Connection engine" "Motor de conexión"
    $controls["S1GroupHeading"].Text = T "Windows Openness access" "Permiso de acceso en Windows"
    $controls["BtnDoctor"].Content = T "Full check (doctor)" "Diagnóstico completo"
    $controls["BtnRefresh"].Content = T "Refresh" "Actualizar"

    $controls["S2Title"].Text = T "What should the AI be allowed to do?" "¿Qué puede hacer la IA con tus proyectos?"
    $controls["S2Desc"].Text = T "Choose your comfort level. You can change this anytime by opening this wizard again." "Elige tu nivel de seguridad. Puedes cambiarlo cuando quieras volviendo a abrir este asistente."
    $controls["RbTier0Title"].Text = T "Read-only inspection" "Solo consulta"
    $controls["RbTier0Badge"].Text = T "RECOMMENDED" "RECOMENDADO"
    $controls["RbTier0Desc"].Text = T "Safest way to start. The AI can read your project, explain blocks, search tags, and check compile errors. It cannot modify anything or touch a PLC." "La forma más segura de empezar. La IA lee tu proyecto, explica bloques, busca variables y revisa errores. No modifica nada ni toca el PLC."
    $controls["RbTier1Title"].Text = T "Edit local project (offline)" "Editar proyecto en tu PC"
    $controls["RbTier1Badge"].Text = T "OFFLINE ONLY" "SOLO OFFLINE"
    $controls["RbTier1Desc"].Text = T "The AI can create and edit PLC blocks, tag tables, UDTs, and HMI screens on disk. Downloading to a real PLC remains strictly blocked." "La IA puede crear y modificar bloques, tablas de variables, UDTs y pantallas HMI en tu equipo. La descarga a un PLC real sigue bloqueada."
    $controls["RbTier2Title"].Text = T "Connect & download to live PLC" "Conectar y descargar a PLC real"
    $controls["RbTier2Badge"].Text = T "LAB / TEST BENCH" "SOLO LABORATORIO"
    $controls["RbTier2Desc"].Text = T "Enables online writes and downloading straight to a connected PLC. Use ONLY on test benches — never on production machinery." "Permite escribir online y descargar en un PLC conectado. Úsalo únicamente en bancos de prueba, nunca en máquinas en producción."
    $controls["S2Note"].Text = T "Every blocked or write action is recorded in a local audit log with passwords and secrets automatically hidden." "Cada acción bloqueada o de escritura queda guardada en un registro de auditoría local ocultando contraseñas y secretos."

    $controls["S3Title"].Text = T "Where will you use the AI?" "¿Dónde vas a usar la IA?"
    $controls["S3Desc"].Text = T "We auto-detected the apps installed on this PC. Existing settings are always backed up (*.bak) before changes." "Hemos marcado las aplicaciones detectadas en tu equipo. Siempre guardamos copia de seguridad (*.bak) antes de cambiar nada."
    $controls["BtnSelDetected"].Content = T "Only detected" "Solo detectadas"
    $controls["BtnSelAll"].Content = T "Select all" "Todas"
    $controls["BtnSelNone"].Content = T "Clear" "Ninguna"
    foreach ($item in $script:HostButtons) {
        if ($item.Host.Detected) {
            $item.DetLabel.Text = T "DETECTED" "DETECTADO"
        }
    }

    $controls["ExpAdvanced"].Header = T "Advanced options (optional)" "Opciones avanzadas (opcional)"
    $controls["LblAdvLang"].Text = T "Server response language" "Idioma del servidor"
    $controls["LblAdvProfile"].Text = T "Tool list size" "Lista de herramientas"
    $controls["LblAdvAudit"].Text = T "Audit log (audit.jsonl)" "Registro de auditoría"
    $controls["ChkS7Plus"].Content = T "Include S7CommPlusDriver (LGPL-3.0 opt-in; default is 100% MIT)" "Incluir S7CommPlusDriver (LGPL-3.0 opcional; defecto 100% MIT)"

    $prevLangIdx = $controls["CmbSrvLang"].SelectedIndex
    if ($prevLangIdx -lt 0) { $prevLangIdx = if ($script:UiLang -eq "es") { 0 } else { 1 } }
    $controls["CmbSrvLang"].Items.Clear()
    [void]$controls["CmbSrvLang"].Items.Add("Español (es)")
    [void]$controls["CmbSrvLang"].Items.Add("English (en)")
    [void]$controls["CmbSrvLang"].Items.Add((T "Automatic (OS)" "Automático (SO)"))
    $controls["CmbSrvLang"].SelectedIndex = $prevLangIdx

    $prevProfIdx = $controls["CmbProfile"].SelectedIndex
    if ($prevProfIdx -lt 0) { $prevProfIdx = 0 }
    $controls["CmbProfile"].Items.Clear()
    [void]$controls["CmbProfile"].Items.Add((T "Lite — recommended (IDE friendly)" "Lite — recomendado"))
    [void]$controls["CmbProfile"].Items.Add((T "Full — all 239 tools" "Full — las 239 herramientas"))
    $controls["CmbProfile"].SelectedIndex = $prevProfIdx

    $prevAuditIdx = $controls["CmbAudit"].SelectedIndex
    if ($prevAuditIdx -lt 0) { $prevAuditIdx = 0 }
    $controls["CmbAudit"].Items.Clear()
    [void]$controls["CmbAudit"].Items.Add((T "Default" "Por defecto"))
    [void]$controls["CmbAudit"].Items.Add((T "Custom file..." "Otra ruta..."))
    [void]$controls["CmbAudit"].Items.Add((T "Disabled" "Desactivado"))
    $controls["CmbAudit"].SelectedIndex = $prevAuditIdx

    $controls["S4Title"].Text = T "Ready to apply your setup" "Todo listo para aplicar"
    $controls["S4Desc"].Text = T "Review your choices below and click the button to configure your AI apps automatically." "Revisa tu resumen y pulsa el botón para dejar tus aplicaciones listas en segundos."
    $controls["S4SumHeading"].Text = T "Summary" "Resumen"
    $controls["S4SumVerLbl"].Text = T "TIA Portal:" "TIA Portal:"
    $controls["S4SumPermLbl"].Text = T "AI Permissions:" "Permisos IA:"
    $controls["S4SumAppsLbl"].Text = T "Selected Apps:" "Aplicaciones:"
    $controls["BtnApply"].Content = T "Apply configuration" "Aplicar configuración"
    $controls["BtnCopySnippet"].Content = T "Copy manual JSON / YAML" "Copiar JSON / YAML manual"

    $controls["S4NextHeading"].Text = T "What to do next" "¿Qué hacer después?"
    $controls["S4Next1"].Text = T "1. Restart your AI app (you do NOT need to open tia.cmd manually)." "1. Reinicia tu aplicación de IA (NO hace falta abrir tia.cmd a mano)."
    $controls["S4Next2"].Text = T "2. Optionally open a project in TIA Portal as you normally do." "2. Opcionalmente abre un proyecto en TIA Portal como siempre."
    $controls["S4Next3"].Text = T "3. Start a chat and paste this first prompt:" "3. Abre un chat y pega este primer mensaje:"
    $controls["S4PromptSample"].Text = T "Call Bootstrap, connect to TIA Portal, attach to my open project, and show me the device tree and PLC blocks." "Ejecuta Bootstrap, conéctate a TIA Portal, adjúntate al proyecto abierto y muéstrame el árbol de dispositivos y los bloques del PLC."
    $controls["BtnCopyPrompt"].Content = T "Copy example prompt" "Copiar mensaje de ejemplo"

    $controls["ExpLog"].Header = T "Technical log (for troubleshooting)" "Ver registro técnico"
    $controls["BtnClearLog"].Content = T "Clear log" "Limpiar registro"
    $controls["BtnBack"].Content = T "<  Back" "<  Atrás"

    Refresh-Status $false
    Set-Step $script:CurrentStep
}

# ---- Deadlock-free Async Process Runner (DispatcherTimer) ----
$script:JobQueue = New-Object System.Collections.Queue
$script:ActiveJob = $null
$script:BusyControls = @(
    $controls["BtnBuildOneClick"], $controls["BtnFixGroup"], $controls["BtnDoctor"],
    $controls["BtnRefresh"], $controls["BtnApply"], $controls["BtnCopySnippet"],
    $controls["BtnLangEs"], $controls["BtnLangEn"]
)

$script:PollTimer = New-Object System.Windows.Threading.DispatcherTimer
$script:PollTimer.Interval = [TimeSpan]::FromMilliseconds(150)

function Set-Busy([bool]$busy) {
    foreach ($c in $script:BusyControls) { $c.IsEnabled = (-not $busy) }
    $vis = if ($busy) { [System.Windows.Visibility]::Visible } else { [System.Windows.Visibility]::Collapsed }
    $controls["ProgStep1"].Visibility = $vis
    $controls["ProgStep4"].Visibility = $vis
}

function Read-NewText([string]$path, [ref]$offset) {
    if (-not (Test-Path -LiteralPath $path -ErrorAction SilentlyContinue)) { return "" }
    try {
        $fs = New-Object System.IO.FileStream($path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        try {
            if ($fs.Length -le $offset.Value) { return "" }
            [void]$fs.Seek($offset.Value, [System.IO.SeekOrigin]::Begin)
            $sr = New-Object System.IO.StreamReader($fs, [System.Text.Encoding]::UTF8)
            $chunk = $sr.ReadToEnd()
            $offset.Value = $fs.Length
            return $chunk
        } finally {
            $fs.Dispose()
        }
    } catch { return "" }
}

function Start-NextJob {
    if ($null -ne $script:ActiveJob) { return }
    if ($script:JobQueue.Count -eq 0) {
        $script:PollTimer.Stop()
        Set-Busy $false
        return
    }
    $job = $script:JobQueue.Dequeue()
    $outFile = Join-Path $env:TEMP ("tia-wpf-out-" + [Guid]::NewGuid().ToString("N") + ".log")
    $errFile = Join-Path $env:TEMP ("tia-wpf-err-" + [Guid]::NewGuid().ToString("N") + ".log")
    $argLine = ($job.Args | ForEach-Object { Quote-Arg $_ }) -join " "
    Append-Log ("> " + $job.Label)
    $controls["TxtStep1Status"].Text = $job.Label
    $controls["TxtStep4Status"].Text = $job.Label
    try {
        $proc = Start-Process -FilePath $job.Exe -ArgumentList $argLine -WorkingDirectory $script:RepoRoot -NoNewWindow -PassThru -RedirectStandardOutput $outFile -RedirectStandardError $errFile
        $script:ActiveJob = @{
            Process   = $proc
            OutFile   = $outFile
            ErrFile   = $errFile
            OutOffset = 0L
            ErrOffset = 0L
            Captured  = New-Object System.Text.StringBuilder
            OnDone    = $job.OnDone
        }
        Set-Busy $true
        $script:PollTimer.Start()
    } catch {
        Append-Log ("[ERROR] " + $_.Exception.Message)
        $controls["ExpLog"].IsExpanded = $true
        Remove-Item -Force $outFile, $errFile -ErrorAction SilentlyContinue
        Start-NextJob
    }
}

$script:PollTimer.Add_Tick({
    if ($null -eq $script:ActiveJob) { Start-NextJob; return }
    $j = $script:ActiveJob
    $oRef = [ref]$j.OutOffset
    $eRef = [ref]$j.ErrOffset
    $outChunk = Read-NewText $j.OutFile $oRef
    $j.OutOffset = $oRef.Value
    $errChunk = Read-NewText $j.ErrFile $eRef
    $j.ErrOffset = $eRef.Value
    if ($outChunk) {
        [void]$j.Captured.Append($outChunk)
        Append-Log $outChunk
    }
    if ($errChunk) { Append-Log $errChunk }
    if ($j.Process.HasExited) {
        $exitCode = $j.Process.ExitCode
        $capturedText = $j.Captured.ToString()
        $doneCb = $j.OnDone
        Remove-Item -Force $j.OutFile, $j.ErrFile -ErrorAction SilentlyContinue
        $script:ActiveJob = $null
        if ($doneCb) { & $doneCb $exitCode $capturedText }
        Start-NextJob
    }
})

function Enqueue-Job([string]$label, [string]$exe, [string[]]$jobArgs, [scriptblock]$onDone = $null) {
    $script:JobQueue.Enqueue(@{ Label = $label; Exe = $exe; Args = $jobArgs; OnDone = $onDone })
    Start-NextJob
}

function Enqueue-Build([string[]]$versions, [scriptblock]$afterAll = $null) {
    $targets = if ($versions.Count -eq 1) { @($versions[0]) } else { @("auto") }
    foreach ($ver in $targets) {
        $psArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $script:BuildScript, "-TiaVersion", $ver, "-Lang", $script:UiLang)
        if ($controls["ChkS7Plus"].IsChecked) { $psArgs += "-IncludeS7CommPlus" }
        $lbl = (T "Building engine for TIA ($ver)..." "Compilando motor para TIA ($ver)...")
        Enqueue-Job $lbl "powershell.exe" $psArgs ({
            param($code, $text)
            Refresh-Status $true
            if ($code -eq 0) {
                $controls["TxtStep1Status"].Text = T "Engine compiled successfully!" "Motor compilado correctamente."
                if ($afterAll) { & $afterAll }
            } else {
                $controls["TxtStep1Status"].Text = T "Build failed (see Technical Log in Step 4)." "La compilación falló (revisa el registro técnico en Paso 4)."
                $controls["ExpLog"].IsExpanded = $true
            }
        }.GetNewClosure())
    }
}

function Run-Apply([string[]]$versions, [string[]]$hostNames) {
    $total = 0
    foreach ($v in $versions) { if (Get-BuiltEnginePath $v) { $total += $hostNames.Count } }
    $idx = 0
    foreach ($ver in $versions) {
        $exe = Get-BuiltEnginePath $ver
        if (-not $exe) {
            Append-Log (T "[SKIP] TIA V$ver is not built." "[OMIT] TIA V$ver no está compilado.")
            continue
        }
        foreach ($hn in $hostNames) {
            $idx++
            $cfgArgs = Build-ConfigArgs $ver $hn $false
            $isLast = ($idx -eq $total)
            $lbl = (T "Configuring $hn (TIA V$ver)..." "Configurando $hn (TIA V$ver)...")
            Enqueue-Job $lbl $exe $cfgArgs ({
                param($code, $text)
                if ($code -ne 0) {
                    Append-Log (T "[FAIL] Exit code $code" "[FAIL] Código de salida $code")
                    $controls["ExpLog"].IsExpanded = $true
                }
                if ($isLast) {
                    $controls["TxtStep4Status"].Text = T "Done! Restart your AI app(s) and you're ready to go." "¡Listo! Reinicia tus aplicaciones de IA para empezar."
                    [System.Windows.MessageBox]::Show(
                        (T "Setup complete!`r`n`r`nRestart your AI app(s) and paste the example prompt.`r`nYou do NOT need to leave tia.cmd open." "¡Configuración completada!`r`n`r`nReinicia tus aplicaciones de IA y pega el mensaje de ejemplo.`r`nNO hace falta dejar tia.cmd abierto."),
                        "TIA Portal MCP",
                        [System.Windows.MessageBoxButton]::OK,
                        [System.Windows.MessageBoxImage]::Information) | Out-Null
                }
            }.GetNewClosure())
        }
    }
}

# ---- Event Wiring ----
$controls["BtnLangEs"].Add_Click({ $script:UiLang = "es"; Apply-Language })
$controls["BtnLangEn"].Add_Click({ $script:UiLang = "en"; Apply-Language })

$controls["NavStep1"].Add_Click({ Set-Step 1 })
$controls["NavStep2"].Add_Click({ Set-Step 2 })
$controls["NavStep3"].Add_Click({ Set-Step 3 })
$controls["NavStep4"].Add_Click({ Set-Step 4 })

$controls["BtnBack"].Add_Click({ Set-Step ($script:CurrentStep - 1) })
$controls["BtnNext"].Add_Click({
    if ($script:CurrentStep -lt 4) { Set-Step ($script:CurrentStep + 1) } else { $window.Close() }
})

foreach ($vn in @("BtnVer21", "BtnVer20", "BtnVer19")) {
    $controls[$vn].Add_Click({
        if (@(Get-SelectedVersions).Count -gt 1) { $controls["ChkSideBySide"].IsChecked = $true }
        Update-Summary
    })
}

$controls["BtnRefresh"].Add_Click({
    Refresh-Status $false
    $controls["TxtStep1Status"].Text = T "Status updated." "Estado actualizado."
})

$controls["BtnBuildOneClick"].Add_Click({
    $sel = @(Get-SelectedVersions)
    if ($sel.Count -eq 0) { $sel = @("auto") }
    Enqueue-Build $sel $null
})

$controls["BtnFixGroup"].Add_Click({
    $exe = Get-AnyBuiltEngine
    if (-not $exe) {
        [System.Windows.MessageBox]::Show(
            (T "Click 'Build now' first so Windows access can be activated automatically." "Pulsa primero 'Compilar ahora' para activar el permiso automáticamente."),
            "TIA Portal MCP",
            [System.Windows.MessageBoxButton]::OK,
            [System.Windows.MessageBoxImage]::Information) | Out-Null
        return
    }
    Enqueue-Job (T "Activating Windows Openness access (UAC prompt)..." "Activando permiso Windows Openness (solicita UAC)...") $exe @("doctor", "--fix", "--lang", $script:UiLang) {
        param($code, $text)
        Refresh-Status $false
        $controls["TxtStep1Status"].Text = T "Done. Sign out of Windows and sign back in for the group change to take effect." "Hecho. Cierra sesión en Windows y vuelve a entrar para aplicar el cambio."
    }
})

$controls["BtnDoctor"].Add_Click({
    $exe = Get-AnyBuiltEngine
    if (-not $exe) {
        [System.Windows.MessageBox]::Show(
            (T "Click 'Build now' first to run diagnostics." "Pulsa primero 'Compilar ahora' para ejecutar el diagnóstico."),
            "TIA Portal MCP",
            [System.Windows.MessageBoxButton]::OK,
            [System.Windows.MessageBoxImage]::Information) | Out-Null
        return
    }
    $controls["ExpLog"].IsExpanded = $true
    Enqueue-Job (T "Running full check (doctor)..." "Ejecutando diagnóstico completo...") $exe @("doctor", "--lang", $script:UiLang) {
        param($code, $text)
        $controls["TxtStep1Status"].Text = if ($code -eq 0) {
            T "Diagnostics passed — see Step 4 log for details." "Diagnóstico correcto — detalles en el registro del Paso 4."
        } else {
            T "Diagnostics found item(s) to review — see Step 4 log." "Revisa los avisos en el registro técnico del Paso 4."
        }
    }
})

$controls["BtnSelDetected"].Add_Click({
    foreach ($item in $script:HostButtons) { $item.Button.IsChecked = [bool]$item.Host.Detected }
    Update-Summary
})
$controls["BtnSelAll"].Add_Click({
    foreach ($item in $script:HostButtons) { $item.Button.IsChecked = $true }
    Update-Summary
})
$controls["BtnSelNone"].Add_Click({
    foreach ($item in $script:HostButtons) { $item.Button.IsChecked = $false }
    Update-Summary
})

$controls["CmbAudit"].Add_SelectionChanged({
    $custom = ($controls["CmbAudit"].SelectedIndex -eq 1)
    $controls["TxtAuditPath"].IsEnabled = $custom
    $controls["BtnAuditBrowse"].IsEnabled = $custom
})

$controls["BtnAuditBrowse"].Add_Click({
    $dlg = New-Object Microsoft.Win32.SaveFileDialog
    $dlg.Filter = "JSONL (*.jsonl)|*.jsonl|All files (*.*)|*.*"
    $dlg.FileName = "audit.jsonl"
    if ($dlg.ShowDialog() -eq $true) {
        $controls["TxtAuditPath"].Text = $dlg.FileName
    }
})

$controls["BtnCopyPrompt"].Add_Click({
    try {
        [System.Windows.Clipboard]::SetText($controls["S4PromptSample"].Text)
        $controls["TxtStep4Status"].Text = T "Example prompt copied to clipboard!" "Mensaje de ejemplo copiado al portapapeles."
    } catch { }
})

$controls["BtnCopySnippet"].Add_Click({
    $sel = @(Get-SelectedVersions)
    if ($sel.Count -eq 0) {
        [System.Windows.MessageBox]::Show(
            (T "Select at least one TIA Portal version in Step 1." "Selecciona al menos una versión de TIA Portal en el Paso 1."),
            "TIA Portal MCP",
            [System.Windows.MessageBoxButton]::OK,
            [System.Windows.MessageBoxImage]::Warning) | Out-Null
        return
    }
    $ver = $sel[0]
    $exe = Get-BuiltEnginePath $ver
    if (-not $exe) {
        [System.Windows.MessageBox]::Show(
            (T "Build TIA V$ver in Step 1 first." "Compila primero TIA V$ver en el Paso 1."),
            "TIA Portal MCP",
            [System.Windows.MessageBoxButton]::OK,
            [System.Windows.MessageBoxImage]::Warning) | Out-Null
        return
    }
    $cfgArgs = Build-ConfigArgs $ver "" $true
    Enqueue-Job (T "Generating manual snippet (V$ver)..." "Generando configuración manual (V$ver)...") $exe $cfgArgs {
        param($code, $text)
        if ($code -eq 0 -and -not [string]::IsNullOrWhiteSpace($text)) {
            try {
                [System.Windows.Clipboard]::SetText($text)
                $controls["TxtStep4Status"].Text = T "Manual JSON / YAML / TOML copied to clipboard!" "Configuración JSON / YAML / TOML copiada al portapapeles."
            } catch { }
        } else {
            $controls["ExpLog"].IsExpanded = $true
        }
    }
})

$controls["BtnClearLog"].Add_Click({ $controls["TxtLog"].Clear() })

$controls["BtnApply"].Add_Click({
    $selVers = @(Get-SelectedVersions)
    if ($selVers.Count -eq 0) {
        [System.Windows.MessageBox]::Show(
            (T "Please select at least one TIA Portal version in Step 1." "Por favor, selecciona al menos una versión de TIA Portal en el Paso 1."),
            "TIA Portal MCP",
            [System.Windows.MessageBoxButton]::OK,
            [System.Windows.MessageBoxImage]::Warning) | Out-Null
        Set-Step 1
        return
    }
    $selHosts = @(Get-SelectedHosts)
    if ($selHosts.Count -eq 0) {
        [System.Windows.MessageBox]::Show(
            (T "Please select at least one AI app in Step 3." "Por favor, selecciona al menos una aplicación de IA en el Paso 3."),
            "TIA Portal MCP",
            [System.Windows.MessageBoxButton]::OK,
            [System.Windows.MessageBoxImage]::Warning) | Out-Null
        Set-Step 3
        return
    }
    if ($controls["RbTier2"].IsChecked) {
        $confirm = [System.Windows.MessageBox]::Show(
            (T "WARNING: This permission lets the AI download and modify a LIVE PLC.`r`n`r`nUse ONLY on test benches. Continue?" "ATENCIÓN: Este permiso permite a la IA descargar y modificar un PLC REAL.`r`n`r`nÚsalo SOLO en bancos de prueba. ¿Continuar?"),
            (T "Confirm Live PLC Access" "Confirmar acceso a PLC real"),
            [System.Windows.MessageBoxButton]::YesNo,
            [System.Windows.MessageBoxImage]::Warning)
        if ($confirm -ne [System.Windows.MessageBoxResult]::Yes) { return }
    }

    $missing = @($selVers | Where-Object { -not (Get-BuiltEnginePath $_) })
    if ($missing.Count -gt 0) {
        $mText = ($missing | ForEach-Object { "V$_" }) -join ", "
        $ask = [System.Windows.MessageBox]::Show(
            (T "The local engine for $mText is not built yet. Build it automatically now?" "El motor local para $mText aún no está compilado. ¿Compilarlo automáticamente ahora?"),
            "TIA Portal MCP",
            [System.Windows.MessageBoxButton]::YesNo,
            [System.Windows.MessageBoxImage]::Question)
        if ($ask -eq [System.Windows.MessageBoxResult]::Yes) {
            Enqueue-Build $missing ({ Run-Apply $selVers $selHosts }.GetNewClosure())
            return
        }
        $selVers = @($selVers | Where-Object { Get-BuiltEnginePath $_ })
        if ($selVers.Count -eq 0) { return }
    }

    Run-Apply $selVers $selHosts
})

# Initialize
Apply-Language
Refresh-Status $true
Set-Step 1

if ($SelfTest) {
    foreach ($s in @(1, 2, 3, 4, 1)) { Set-Step $s }

    $controls["RbTier0"].IsChecked = $true
    $controls["CmbProfile"].SelectedIndex = 0
    $controls["CmbAudit"].SelectedIndex = 0
    $controls["ChkSideBySide"].IsChecked = $false
    $t0 = (Build-ConfigArgs "19" "Antigravity" $false) -join " "
    if ($t0 -notmatch '--tia-major-version 19 --host Antigravity') { throw "SelfTest Tier 0 mismatch: $t0" }
    if ($t0 -match '--allow-write|--allow-plc-download|--full') { throw "SelfTest Tier 0 leaked flags: $t0" }

    $controls["RbTier1"].IsChecked = $true
    $controls["ChkSideBySide"].IsChecked = $true
    $controls["CmbProfile"].SelectedIndex = 1
    $controls["CmbAudit"].SelectedIndex = 2
    $t1 = (Build-ConfigArgs "20" "DeepSeek Harness" $false) -join " "
    foreach ($tok in @("--tia-major-version 20", "--host DeepSeek Harness", "--versioned-name", "--full", "--allow-write", "--audit-log off")) {
        if (-not $t1.Contains($tok)) { throw "SelfTest Tier 1 missing '$tok' in: $t1" }
    }

    $controls["RbTier2"].IsChecked = $true
    $t2 = (Build-ConfigArgs "21" "Cursor" $false) -join " "
    if (-not ($t2.Contains("--allow-write") -and $t2.Contains("--allow-plc-download"))) { throw "SelfTest Tier 2 missing flags: $t2" }

    $script:UiLang = "en"; Apply-Language
    if ($controls["S1Title"].Text -notmatch "check your PC") { throw "SelfTest EN switch failed" }
    $script:UiLang = "es"; Apply-Language
    if ($controls["S1Title"].Text -notmatch "comprobemos tu equipo") { throw "SelfTest ES switch failed" }

    if ($script:HostButtons.Count -ne 10) { throw "SelfTest expected 10 host cards, got $($script:HostButtons.Count)" }
    Write-Host "[OK] WPF Setup-McpGui.ps1 SelfTest PASSED (4 steps, 10 host cards, TIA installed=[$($script:InstalledVersions -join ',')], built=[$($script:BuiltVersions -join ',')], Tier0/1/2 verified, EN/ES verified)."
    $window.Close()
    exit 0
}

if ($CaptureDir) {
    $outDir = [System.IO.Path]::GetFullPath($CaptureDir)
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null

    function Invoke-DoEvents {
        $frame = New-Object System.Windows.Threading.DispatcherFrame
        $cb = [System.Windows.Threading.DispatcherOperationCallback]{ param($f) $f.Continue = $false; return $null }
        [void][System.Windows.Threading.Dispatcher]::CurrentDispatcher.BeginInvoke([System.Windows.Threading.DispatcherPriority]::ApplicationIdle, $cb, $frame)
        [System.Windows.Threading.Dispatcher]::PushFrame($frame)
    }

    function Save-WindowFrame([System.Windows.Window]$win, [string]$pngPath) {
        Invoke-DoEvents
        $win.UpdateLayout()
        Invoke-DoEvents
        $target = $win.Content
        $w = [int][Math]::Round($target.ActualWidth)
        $h = [int][Math]::Round($target.ActualHeight)
        if ($w -lt 100 -or $h -lt 100) { $w = 944; $h = 661 }
        $rtb = New-Object System.Windows.Media.Imaging.RenderTargetBitmap($w, $h, 96, 96, [System.Windows.Media.PixelFormats]::Pbgra32)
        $rtb.Render($target)
        $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
        $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($rtb))
        $fs = [System.IO.File]::Open($pngPath, [System.IO.FileMode]::Create)
        try { $enc.Save($fs) } finally { $fs.Dispose() }
        return $rtb
    }

    function Add-GifLoopAndDelay([byte[]]$raw, [uint16]$delayCs) {
        $ms = New-Object System.IO.MemoryStream
        $delayLo = [byte]($delayCs -band 0xFF)
        $delayHi = [byte](($delayCs -shr 8) -band 0xFF)
        # Header (force GIF89a)
        $ms.Write([byte[]]@(0x47,0x49,0x46,0x38,0x39,0x61), 0, 6)
        # Logical Screen Descriptor (7 bytes)
        $ms.Write($raw, 6, 7)
        $pos = 13
        if (($raw[10] -band 0x80) -ne 0) {
            $gctSize = 3 * (1 -shl (($raw[10] -band 0x07) + 1))
            $ms.Write($raw, $pos, $gctSize)
            $pos += $gctSize
        }
        # NETSCAPE2.0 infinite loop application extension (19 bytes)
        $netscape = [byte[]]@(0x21,0xFF,0x0B,0x4E,0x45,0x54,0x53,0x43,0x41,0x50,0x45,0x32,0x2E,0x30,0x03,0x01,0x00,0x00,0x00)
        $ms.Write($netscape, 0, $netscape.Length)
        $lastWasGce = $false
        while ($pos -lt $raw.Length) {
            $b = $raw[$pos]
            if ($b -eq 0x3B) {
                $ms.WriteByte(0x3B)
                break
            } elseif ($b -eq 0x21) {
                $label = $raw[$pos + 1]
                $ms.Write($raw, $pos, 2)
                $pos += 2
                if ($label -eq 0xF9) {
                    $lastWasGce = $true
                    $sz = $raw[$pos]
                    $gce = New-Object byte[] ($sz + 1)
                    [Array]::Copy($raw, $pos, $gce, 0, $sz + 1)
                    if ($sz -ge 4) {
                        $gce[1] = [byte](($gce[1] -band 0xE3) -bor 0x08) # restore to background
                        $gce[2] = $delayLo
                        $gce[3] = $delayHi
                    }
                    $ms.Write($gce, 0, $gce.Length)
                    $pos += $sz + 1
                    $ms.WriteByte(0x00)
                    $pos += 1
                } else {
                    while ($raw[$pos] -ne 0) {
                        $sz = $raw[$pos]
                        $ms.Write($raw, $pos, $sz + 1)
                        $pos += $sz + 1
                    }
                    $ms.WriteByte(0x00)
                    $pos += 1
                }
            } elseif ($b -eq 0x2C) {
                if (-not $lastWasGce) {
                    $gce = [byte[]]@(0x21,0xF9,0x04,0x08,$delayLo,$delayHi,0x00,0x00)
                    $ms.Write($gce, 0, $gce.Length)
                }
                $lastWasGce = $false
                $ms.Write($raw, $pos, 10)
                $packed = $raw[$pos + 9]
                $pos += 10
                if (($packed -band 0x80) -ne 0) {
                    $lctSize = 3 * (1 -shl (($packed -band 0x07) + 1))
                    $ms.Write($raw, $pos, $lctSize)
                    $pos += $lctSize
                }
                # LZW minimum code size
                $ms.WriteByte($raw[$pos]); $pos++
                while ($raw[$pos] -ne 0) {
                    $sz = $raw[$pos]
                    $ms.Write($raw, $pos, $sz + 1)
                    $pos += $sz + 1
                }
                $ms.WriteByte(0x00)
                $pos += 1
            } else {
                break
            }
        }
        return $ms.ToArray()
    }

    $window.ShowActivated = $false
    $window.WindowStartupLocation = [System.Windows.WindowStartupLocation]::Manual
    $window.Left = -10000
    $window.Top = -10000
    $window.Show()

    $frames = New-Object System.Collections.Generic.List[System.Windows.Media.Imaging.BitmapSource]

    # Pre-select Antigravity, DeepSeek Harness, Cursor, and VS Code so the screenshot showcases real compatibility cleanly.
    foreach ($item in $script:HostButtons) {
        $item.Button.IsChecked = ($item.Host.Name -in @("Antigravity", "DeepSeek Harness", "Cursor", "VS Code"))
    }
    $controls["TxtStep1Status"].Text = ""

    Set-Step 1
    $frames.Add((Save-WindowFrame $window (Join-Path $outDir "wizard-step1-pc.png")))

    Set-Step 2
    $controls["RbTier0"].IsChecked = $true
    $frames.Add((Save-WindowFrame $window (Join-Path $outDir "wizard-step2-permissions.png")))

    $controls["RbTier1"].IsChecked = $true
    $tmpTier1 = Join-Path $outDir "_tmp-wizard-tier1.png"
    $frames.Add((Save-WindowFrame $window $tmpTier1))
    $controls["RbTier0"].IsChecked = $true

    Set-Step 3
    $frames.Add((Save-WindowFrame $window (Join-Path $outDir "wizard-step3-apps.png")))

    Set-Step 4
    $controls["RbTier0"].IsChecked = $true
    Update-Summary
    $controls["TxtStep4Status"].Text = T "Done! Restart your AI app(s) and you're ready to go." "¡Listo! Reinicia tus aplicaciones de IA para empezar."
    $frames.Add((Save-WindowFrame $window (Join-Path $outDir "wizard-step4-apply.png")))

    $gifEnc = New-Object System.Windows.Media.Imaging.GifBitmapEncoder
    foreach ($fr in $frames) {
        $gifEnc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($fr))
    }
    $tmpMs = New-Object System.IO.MemoryStream
    $gifEnc.Save($tmpMs)
    $loopedBytes = Add-GifLoopAndDelay $tmpMs.ToArray() 180
    $gifPath = Join-Path $outDir "demo-wizard-setup.gif"
    [System.IO.File]::WriteAllBytes($gifPath, $loopedBytes)
    $tmpMs.Dispose()
    Remove-Item -Force $tmpTier1 -ErrorAction SilentlyContinue

    $window.Close()
    Write-Host "[OK] Captured 4 PNG screenshots and looping demo-wizard-setup.gif ($($loopedBytes.Length) bytes) in $outDir"
    exit 0
}

[void]$window.ShowDialog()
exit 0
