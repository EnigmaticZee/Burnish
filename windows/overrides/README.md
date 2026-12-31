# Community fixes for Windows apps

Burnish fetches `community-overrides.json` at most once a day, so a fix here reaches everybody without a new
Burnish. It can be switched off in Settings, and a person's own answer in the app always wins.

```json
{
  "schema": 1,
  "matches": [
    { "name": "Some App", "publisher": "Some Company", "package": "SomeCompany.SomeApp" },
    { "name": "Not In WinGet", "publisher": "Some Company", "package": null }
  ],
  "feeds": [
    { "name": "Another App", "publisher": "Its Maker", "github": "owner/project" }
  ]
}
```

- `name` and `publisher` are what Windows shows in Settings, Apps. Both are needed. Version numbers don't matter.
- `matches` says which package in Microsoft's WinGet catalogue an app is, or `null` when it isn't there. It is
  only used where Burnish isn't sure by itself.
- `feeds` says where an app's releases are, for apps Burnish can't place. Burnish only reads the newest
  version there. It never installs from this list: the person gets the maker's page.
- In the pull request, link the maker's page that shows the project is theirs.
