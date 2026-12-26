# TDR 0027: The backup's sha lookup sends the default media type

```meta
date: 2026-12-10
related: [".devbook/arc42/adr/0010-backup-is-the-database-committed-to-a-repository.md", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: high
```

## Status

```meta
```

**Identified** — 2026-12-10, while scoping how to keep the request log out of the backup
(local ADR 0010, History, 2026-12-10). No remedy is built yet; a flow-code run takes it.

## The debt

```meta
```

`GitHubClient.CommitFileAsync` reads the `sha` of the backup file it replaces with
`GET repos/{owner}/{repo}/contents/backlog/backlog.db`, and sends no media type of its own:

- `TokenTransport` sends `Accept: application/vnd.github+json`, the default.
- `GhCliTransport` sets `Accept` only for GraphQL, so a REST call takes the `gh` CLI's own
  default.

GitHub documents that media type for small files only
([Get repository content](https://docs.github.com/en/rest/repos/contents?apiVersion=2022-11-28#get-repository-content)):

| File size | What the endpoint supports |
| --- | --- |
| 1 MB or smaller | All features |
| Between 1 and 100 MB | Only the raw or object custom media types |
| Over 100 MB | Nothing |

The changelog that raised the limit says the same: "requests for file contents larger than
1 MB must include the .raw custom media type"
([GitHub changelog, 2022-05-03](https://github.blog/changelog/2022-05-03-increased-file-size-limit-when-retrieving-file-contents-via-rest-api/)).
The PUT needs that `sha` to replace an existing file: "Required if you are updating a file"
(same page, "Create or update file contents").

Every realistic backup copy is between 1 and 100 MB: today's 83.1 MiB copy, and the
3.1 MiB copy that local ADR 0010's proposal would leave. The docs do not say what GitHub
answers there, so the lookup rests on undocumented behaviour.

## Impact

```meta
```

Which of three answers GitHub gives today was not observed, so each is a possible state:

- **`200` with `sha` and empty content.** The backup works, by luck.
- **An error status,** as the older `too_large` answer was. `CommitFileAsync` catches only
  `404`, so every backup fails before the PUT, with GitHub's message on the status line.
- **`200` without `sha`.** The PUT goes without one, and GitHub refuses it for an existing
  file.

Either failure leaves the backlog with no new backup while the schedule keeps running.

## Remediation options

```meta
```

### Option A — Send the object media type on the lookup

```meta
```

`Accept: application/vnd.github.object+json` returns the object with its `sha` and an empty
`content`, so nothing is downloaded. The transport port gains a per-call `Accept` header,
honoured by both `TokenTransport` and `GhCliTransport`, and a unit test pins it on the GET.

- *Pro:* the documented answer for 1 to 100 MB, and the smallest change.
- *Con:* `IGitHubTransport` changes for both transports.

### Option B — Read the `sha` from the folder listing or the Git Trees API

```meta
```

- *Pro:* neither call depends on the file's size.
- *Con:* a different endpoint and response shape, for no gain over A under 100 MB.

The raw media type is no option: it downloads the whole file and carries no `sha`.

## Measurable outcome

```meta
```

Resolved when the `sha` lookup sends a media type GitHub documents for 1 to 100 MB on both
transports, and a test proves it.
