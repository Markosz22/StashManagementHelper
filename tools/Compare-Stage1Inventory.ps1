#requires -Version 7.2
# Read-only. Compare PMC inventory saves without printing profile or item IDs.
param(
    [Parameter(Mandatory)][string]$Before,
    [Parameter(Mandatory)][string]$After
)
$ErrorActionPreference = 'Stop'
function Read-InventorySnapshot([string]$Path) {
    $inventory = (Get-Content -Raw -LiteralPath $Path | ConvertFrom-Json -AsHashtable).characters.pmc.Inventory
    if (!$inventory.stash -or !$inventory.items) { throw 'Expected a populated PMC inventory' }
    $items = @{}
    $totals = @{}
    foreach ($item in $inventory.items) {
        if (!$item._id -or $items.ContainsKey($item._id)) { throw 'Missing or duplicate item ID' }
        $items[$item._id] = $item
        $key = "$($item.parentId)/$($item.slotId)/$($item._tpl)/$([bool]$item.upd.SpawnedInSession)"
        $totals[$key] += [long]($item.upd.StackObjectsCount ?? 1)
    }
    return @{ Items = $items; Totals = $totals; Stash = $inventory.stash }
}
$a = Read-InventorySnapshot $Before
$b = Read-InventorySnapshot $After
if ($a.Stash -ne $b.Stash) { throw 'Different stashes' }
$result = [ordered]@{
    Before = $a.Items.Count
    After = $b.Items.Count
    Added = 0
    Removed = 0
    ChangedProtected = 0
    Moved = 0
    OtherChangesToSurvivors = 0
    ChangedQuantityGroups = 0
}
foreach ($id in $a.Items.Keys) {
    $old = $a.Items[$id]
    $new = $b.Items[$id]
    if (($old | ConvertTo-Json -Compress -Depth 100) -ceq ($new | ConvertTo-Json -Compress -Depth 100)) { continue }
    if ($old.upd.PinLockState) { $result.ChangedProtected++ }
    if (!$new) { $result.Removed++; continue }
    if ($old.parentId -eq $a.Stash -and $new.parentId -eq $b.Stash -and
        ($old.location | ConvertTo-Json -Compress) -cne ($new.location | ConvertTo-Json -Compress)) {
        $result.Moved++
        $old.location = $new.location
    }
    if (($old | ConvertTo-Json -Compress -Depth 100) -cne ($new | ConvertTo-Json -Compress -Depth 100)) {
        $result.OtherChangesToSurvivors++
    }
}
foreach ($id in $b.Items.Keys) {
    if (!$a.Items.ContainsKey($id)) { $result.Added++ }
}
foreach ($group in (@($a.Totals.Keys) + @($b.Totals.Keys) | Sort-Object -Unique)) {
    if ($a.Totals[$group] -ne $b.Totals[$group]) { $result.ChangedQuantityGroups++ }
}
[pscustomobject]$result
