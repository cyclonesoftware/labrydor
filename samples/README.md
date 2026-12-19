# Samples

Recipes for the Local Console on a single Agent. They are not live configuration packages;
paths must exist on the machine that runs the Agent.

| Recipe | What it proves |
| --- | --- |
| [incoming-log](incoming-log/README.md) | File create → structured log workflow → history trace |
| [copy-on-arrival](copy-on-arrival/README.md) | File create → copy into a destination directory |

See [docs/operations/local-smoke-test.md](../docs/operations/local-smoke-test.md) for the
end-to-end operator path and [docs/operations/limitations.md](../docs/operations/limitations.md)
before using destructive or network actions.
