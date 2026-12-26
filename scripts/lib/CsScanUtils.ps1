<#
.SYNOPSIS
    Shared line-preserving C# source sanitization utilities for Project Chimera Watchdog auditors.
#>

function Strip-CsCommentsAndStrings {
    param([string]$Source)
    if ([string]::IsNullOrEmpty($Source)) { return "" }

    # Single left-to-right pass preserving exact newline counts so line numbers stay 1:1.
    # Separates: (1) C# 11 raw strings ("""..."""), (2) verbatim/interpolated-verbatim strings (@"...", $@"..." - NO backslash escapes),
    # (3) regular/interpolated strings ("...", $"..."), (4) char literals, (5) block & line comments.
    $rx = '"{3,}[\s\S]*?"{3,}|(?:@\$|\$@|@)"(?:""|[^"])*"|\$?"(?:\\.|[^"\\])*"|''(?:\\.|[^''\\])''|/\*[\s\S]*?\*/|//[^\r\n]*'
    return [regex]::Replace($Source, $rx, {
        param($m)
        $v = $m.Value
        if ($v.StartsWith('/*') -or $v.StartsWith('//')) {
            return ([regex]::Replace($v, '[^\r\n]', ' '))
        }
        if ($v.StartsWith('''')) { return '''''' }
        $nlCount = ([regex]::Matches($v, '\n')).Count
        if ($nlCount -gt 0) {
            return ('""' + ("`n" * $nlCount))
        }
        return '""'
    })
}
