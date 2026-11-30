# Architecture

VORTEX OS uses .NET 10 and WPF. Control Centre and Setup share presentation components and call the same Core, Engine, and Recovery libraries as the CLI. Core owns contracts and compatibility policy. Engine resolves declarative playbooks to compiled operations. Recovery owns local backup and durable rollback records. Updater validates GitHub release metadata and downloads into a versioned staging area.

Per-user operations run as the signed-in user. System settings that require privileged access should have a narrowly scoped, separately approved entry point. The playbook format has no script, executable, URL, or arbitrary registry path fields. Microsoft Windows Setup controls the operating-system installation.
