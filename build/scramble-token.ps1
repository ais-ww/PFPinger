param([string]$In, [string]$Out)
$ErrorActionPreference = 'Stop'

if (-not (Test-Path $In)) { throw "Missing $In - paste the bot token into it." }
$bytes = [Text.Encoding]::ASCII.GetBytes("$(Get-Content -Raw $In)".Trim())
if ($bytes.Length -eq 0) { throw "$In is empty - paste the bot token into it." }

$key = New-Object byte[] $bytes.Length
[Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($key)
$mixed = for ($i = 0; $i -lt $bytes.Length; $i++) { $bytes[$i] -bxor $key[$i] }

$half = [int]($bytes.Length / 2)
$last = $bytes.Length - 1
$code = @"
namespace PFPinger;

internal static partial class Token
{
    private static readonly byte[] A = [$($mixed[0..($half - 1)] -join ',')];
    private static readonly byte[] B = [$($key[$half..$last] -join ',')];
    private static readonly byte[] C = [$($mixed[$half..$last] -join ',')];
    private static readonly byte[] D = [$($key[0..($half - 1)] -join ',')];
}
"@
New-Item -ItemType Directory -Force (Split-Path $Out) | Out-Null
Set-Content -Path $Out -Value $code -Encoding ascii
