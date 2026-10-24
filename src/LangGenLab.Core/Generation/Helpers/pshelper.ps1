# コード生成ラボの補助スクリプト: PowerShell 本物のパーサーで、字句（Token）と構文木（AST）を JSON で書き出す。
# 使い方: pwsh -NoProfile -NonInteractive -File pshelper.ps1 -Path lesson.ps1
param([Parameter(Mandatory = $true)][string]$Path)

[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$tokens = $null
$errors = $null
$ast = [System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path $Path), [ref]$tokens, [ref]$errors)

$ids = [System.Collections.Generic.Dictionary[object, int]]::new([System.Collections.Generic.ReferenceEqualityComparer]::Instance)
$nodes = [System.Collections.Generic.List[object]]::new()
$all = @($ast) + @($ast.FindAll({ $true }, $true))
$next = 0
$unique = [System.Collections.Generic.List[object]]::new()
foreach ($node in $all) {
    if (-not $ids.ContainsKey($node)) { $ids[$node] = $next; $next++; $unique.Add($node) }
}

foreach ($node in $unique) {
    $parentId = -1
    if ($null -ne $node.Parent -and $ids.ContainsKey($node.Parent)) { $parentId = $ids[$node.Parent] }
    $label = ''
    switch ($node) {
        { $_ -is [System.Management.Automation.Language.FunctionDefinitionAst] } { $label = $_.Name; break }
        { $_ -is [System.Management.Automation.Language.VariableExpressionAst] } { $label = '$' + $_.VariablePath.UserPath; break }
        { $_ -is [System.Management.Automation.Language.CommandAst] } { $label = $_.GetCommandName(); break }
        { $_ -is [System.Management.Automation.Language.StringConstantExpressionAst] } { $label = $_.Value; break }
        { $_ -is [System.Management.Automation.Language.ConstantExpressionAst] } { $label = [string]$_.Value; break }
        { $_ -is [System.Management.Automation.Language.BinaryExpressionAst] } { $label = [string]$_.Operator; break }
        { $_ -is [System.Management.Automation.Language.TypeDefinitionAst] } { $label = $_.Name; break }
        { $_ -is [System.Management.Automation.Language.FunctionMemberAst] } { $label = $_.Name; break }
        { $_ -is [System.Management.Automation.Language.PropertyMemberAst] } { $label = $_.Name; break }
        { $_ -is [System.Management.Automation.Language.TypeConstraintAst] } { $label = $_.TypeName.FullName; break }
        { $_ -is [System.Management.Automation.Language.CommandParameterAst] } { $label = '-' + $_.ParameterName; break }
        { $_ -is [System.Management.Automation.Language.ParameterAst] } { $label = '$' + $_.Name.VariablePath.UserPath; break }
    }
    if ($null -eq $label) { $label = '' }
    if ($label.Length -gt 60) { $label = $label.Substring(0, 60) + '…' }
    $nodes.Add([ordered]@{
        id = $ids[$node]; pid = $parentId; k = $node.GetType().Name; l = $label
        s = $node.Extent.StartLineNumber; e = $node.Extent.EndLineNumber
    })
}

$tokenList = foreach ($t in $tokens) {
    [ordered]@{ k = [string]$t.Kind; f = [string]$t.TokenFlags; t = $t.Text; l = $t.Extent.StartLineNumber; c = $t.Extent.StartColumnNumber }
}
$errorList = foreach ($e in $errors) {
    [ordered]@{ m = $e.Message; id = $e.ErrorId; l = $e.Extent.StartLineNumber; c = $e.Extent.StartColumnNumber }
}

[ordered]@{
    version = $PSVersionTable.PSVersion.ToString()
    nodes = @($nodes)
    tokens = @($tokenList)
    errors = @($errorList)
} | ConvertTo-Json -Depth 5 -Compress
