---
name: microsoft-todo-export
description: How a person exports Microsoft To Do through Microsoft Graph so import-inbox keeps each task's stable id.
---

# Getting a Microsoft To Do export

Microsoft To Do has no export button. Microsoft Graph, read with Microsoft's own PowerShell module,
is the route that keeps each task's stable id, which is how a second import recognises the items
the first brought in. The README's
[Microsoft To Do export](../../../README.md#microsoft-to-do-export) compares it with third-party
exporters. Give the person these steps:

1. In PowerShell 7, install the module once:
   `Install-Module Microsoft.Graph.Authentication -Scope CurrentUser`.
2. Sign in read-only with `Connect-MgGraph -Scopes Tasks.Read`, as the account whose To Do is
   exported (work, school or personal). If the sign-in refuses a personal account: sign in at
   [Graph Explorer](https://developer.microsoft.com/graph/graph-explorer), consent to `Tasks.Read`
   under **Modify permissions**, copy the token from the **Access token** tab, and run
   `Connect-MgGraph -AccessToken (ConvertTo-SecureString '<token>' -AsPlainText -Force)`.
3. Run the script below from the folder the export should land in. It writes
   `microsoft-todo-export.json`: every list with every task, as Graph returns them.
4. Give that file to the skill, and delete it once the import is done: it holds every task.

```powershell
function Get-All($uri) {
    $items = @()
    while ($uri) {
        $page = Invoke-MgGraphRequest -Method GET -Uri $uri
        $items += $page.value
        $uri = $page.'@odata.nextLink'
    }
    $items
}
$lists = foreach ($list in Get-All 'v1.0/me/todo/lists') {
    [ordered]@{
        id                = $list.id
        displayName       = $list.displayName
        wellknownListName = $list.wellknownListName
        tasks             = @(Get-All "v1.0/me/todo/lists/$($list.id)/tasks")
    }
}
[ordered]@{
    source     = 'microsoft-graph-todo'
    exportedAt = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
    lists      = @($lists)
} | ConvertTo-Json -Depth 20 | Set-Content -Encoding utf8 microsoft-todo-export.json
```
