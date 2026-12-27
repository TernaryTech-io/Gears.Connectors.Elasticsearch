# Gears.Connectors.Elasticsearch

Use an Elasticsearch cluster or an Elastic Cloud deployment as an environment's search engine in Gears.

This is the Elasticsearch connector for Gears, a self-hosted low-code builder for data-driven applications.
It ships with Gears, so there's nothing to install.

> Early and actively evolving, so it may change. It targets `net10.0`.

## What it adds

- **Search:** ranked, typo-tolerant search of the environment's records and files.

## Credentials

Add one to the project's Vault:

| Credential | Description |
| --- | --- |
| **Elasticsearch** | The cluster's address or an Elastic Cloud id, with an API key, or a user and password. A cluster on the same machine without security needs neither. |

## Building from source

```bash
dotnet build
dotnet test --project tests/Gears.Connectors.Elasticsearch.Tests
```

The tests use a fake cluster. To run the checks against a real one too, set `GEARS_SEARCH_ELASTICSEARCH` to its address.

It's built on [Gears.Core](https://github.com/TernaryTech-io/Gears.Core), at the version `GearsCoreVersion` sets in
`Directory.Packages.props`.

## License

[Mozilla Public License 2.0](https://github.com/TernaryTech-io/Gears.Connectors.Elasticsearch/blob/main/LICENSE). Dependencies keep their own licenses.
