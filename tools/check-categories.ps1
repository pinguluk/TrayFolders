# Checks TrayFolders/categories.json the way the app judges a list it fetches from the main branch
# (Categories.Usable and Categories.Clean in TrayFolders/Categories.cs), plus what the app cannot check
# for itself: the date. Reads files only. The exit code is 0 when the list is fine and 1 when it is not.
#   -Path <file>   the list to check; the one in the repository if left out
#   -Base <file>   the copy on the branch a pull request goes to. When the two lists differ, "updated" has to
#                  be later, because the app only takes a fetched list that is newer than the one it has.
# Run it with pwsh (PowerShell 7): pwsh tools/check-categories.ps1
param([string]$Path = (Join-Path $PSScriptRoot '..\TrayFolders\categories.json'), [string]$Base = '')
$ErrorActionPreference = 'Stop'
$problems = [System.Collections.Generic.List[string]]::new()
$options = [System.Text.Json.JsonDocumentOptions]::new()
$options.CommentHandling = 'Skip'; $options.AllowTrailingCommas = $true   # as the app reads it

function Read-List([string]$file) {
  $text = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $file))
  $root = [System.Text.Json.JsonDocument]::Parse($text, $options).RootElement
  $notes = [System.Collections.Generic.List[string]]::new()
  # The app reads the names of the properties whatever their upper and lower case; the shared list keeps
  # them as they are written here, so that the checks below find them.
  function Prop($el, [string]$name, [string]$where) {
    if ($el.ValueKind -ne 'Object') { return $null }
    foreach ($p in $el.EnumerateObject()) {
      if ($p.Name -ceq $name) { return $p.Value }
      if ($p.Name -eq $name) { $notes.Add("$where'$($p.Name)' must be written '$name'"); return $p.Value }
    }
    $null
  }
  function Strings($el, [string]$what) {
    if ($null -eq $el) { return , @() }
    if ($el.ValueKind -ne 'Array') { $notes.Add("$what must be a list in [ ]"); return , @() }
    , @($el.EnumerateArray() | ForEach-Object { if ($_.ValueKind -eq 'String') { $_.GetString() } else { $notes.Add("$what holds something that is not text: $($_.GetRawText())") } })
  }
  if ($root.ValueKind -ne 'Object') { throw 'the file is not one { } object' }
  $cats = @()
  $c = Prop $root 'categories' ''
  if ($null -ne $c -and $c.ValueKind -ne 'Array') { $notes.Add("'categories' must be a list in [ ]") }
  elseif ($null -ne $c) {
    foreach ($e in $c.EnumerateArray()) {
      if ($e.ValueKind -ne 'Object') { $notes.Add("'categories' holds something that is not a { } category: $($e.GetRawText())"); continue }
      $n = Prop $e 'name' 'a category: '
      $name = if ($null -ne $n -and $n.ValueKind -eq 'String') { $n.GetString() } else { if ($null -ne $n) { $notes.Add("a category's 'name' must be text: $($n.GetRawText())") }; '' }
      $cats += [pscustomobject]@{ Name = $name; Apps = (Strings (Prop $e 'apps' "category '$name': ") "category '$name': 'apps'") }
    }
  }
  $v = Prop $root 'version' ''; $u = Prop $root 'updated' ''; $version = 0
  $leave = Strings (Prop $root 'leaveAlone' '') "'leaveAlone'"
  [pscustomobject]@{
    Length = $text.Length; Notes = $notes
    Version = if ($null -ne $v -and $v.ValueKind -eq 'Number' -and $v.TryGetInt32([ref]$version)) { $version } else { $null }
    Updated = if ($null -ne $u -and $u.ValueKind -eq 'String') { $u.GetString() } else { '' }
    Categories = $cats; LeaveAlone = $leave
    Rules = (($cats | ForEach-Object { "$($_.Name)=" + ($_.Apps -join ',') }) -join ';') + '|' + ($leave -join ',')
  }
}
try { $list = Read-List $Path } catch { "::error file=TrayFolders/categories.json::categories.json cannot be read: $($_.Exception.Message)"; exit 1 }
$list.Notes | ForEach-Object { $problems.Add($_) }

if ($list.Length -gt 1000000) { $problems.Add("the file has $($list.Length) characters; the app refuses a fetched list of more than 1,000,000") }
if ($list.Version -ne 1) { $problems.Add("'version' must be the number 1") }
$day = [datetime]::MinValue
if ($list.Updated -notmatch '^\d{4}-\d{2}-\d{2}$' -or
    -not [datetime]::TryParseExact($list.Updated, 'yyyy-MM-dd', [cultureinfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref]$day)) {
  $problems.Add("'updated' must be a day written as yyyy-MM-dd; found '$($list.Updated)'")
} elseif ($day -gt [datetime]::UtcNow.Date.AddDays(1)) {
  $problems.Add("'updated' is $($list.Updated), a day that has not come yet. Every copy of the app that fetched this list would turn down all later ones until that day")
}

# What the app keeps of each category (Categories.Clean): keywords trimmed and in lower case, at least two
# characters after a leading = or *, each one once. A category with no name or with no such keyword is dropped,
# and the app counts what is left: 3 to 200 categories, 20 to 20000 keywords, names of at most 40 characters.
$rules = 0; $total = 0; $seen = @{}; $names = @{}
foreach ($c in $list.Categories) {
  if ([string]::IsNullOrWhiteSpace($c.Name)) { $problems.Add('a category has no name, so the app drops it'); continue }
  $name = $c.Name.Trim()
  if ($name.Length -gt 40) { $problems.Add("category '$name': the name is longer than 40 characters") }
  if ($names.ContainsKey($name.ToLowerInvariant())) { $problems.Add("category '$name' is there twice") } else { $names[$name.ToLowerInvariant()] = 1 }
  $kept = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
  foreach ($k in $c.Apps) {
    if ($null -eq $k) { continue }
    $clean = $k.Trim().ToLowerInvariant(); $body = $clean.TrimStart('=', '*')
    if ($body.Length -ge 2 -and -not (($clean.StartsWith('=') -or $clean.StartsWith('*')) -and $clean.Length -lt 3)) { [void]$kept.Add($clean) }
    else { $problems.Add("category '$name': '$k' is too short; the app drops keywords of fewer than two characters") }
    if ($k -cne $clean) { $problems.Add("category '$name': '$k' must be lower case, without spaces around it") }
    if ($clean.Length - $body.Length -gt 1) { $problems.Add("category '$name': '$k' has more than one of = and * in front") }
    if ($seen.ContainsKey($clean)) {
      $problems.Add($(if ($seen[$clean] -eq $name) { "category '$name': '$k' is there twice" }
                      else { "'$k' is in '$($seen[$clean])' and in '$name'; the first category wins, so the second entry does nothing" }))
    } else { $seen[$clean] = $name }
  }
  if ($kept.Count -eq 0) { $problems.Add("category '$name' has no keywords the app can use, so the app drops it"); continue }
  $rules++; $total += $kept.Count
}
if ($rules -lt 3 -or $rules -gt 200) { $problems.Add("the app would keep $rules categories; it accepts 3 to 200") }
if ($total -lt 20 -or $total -gt 20000) { $problems.Add("the app would keep $total keywords; it accepts 20 to 20000") }
foreach ($k in $list.LeaveAlone) { if ($null -ne $k -and $k -cne $k.Trim().ToLowerInvariant()) { $problems.Add("leaveAlone: '$k' must be lower case, without spaces around it") } }

if ($Base -and (Test-Path -LiteralPath $Base)) {
  try { $old = Read-List $Base } catch { $old = $null }
  if ($old -and $old.Rules -cne $list.Rules -and [string]::CompareOrdinal($list.Updated, $old.Updated) -le 0) {
    $problems.Add("the list changed but 'updated' is still $($list.Updated) (before: $($old.Updated)). Set it to today's date, or to the next day if today's is taken: the app only takes a list that is newer than the one it has")
  }
}
if ($problems.Count) { $problems | ForEach-Object { "::error file=TrayFolders/categories.json::$_" }; exit 1 }
"categories.json: $rules categories, $total keywords, dated $($list.Updated): fine"
exit 0
