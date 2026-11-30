# Schema Zen - Script and create SQL Server objects quickly

## Schema Zen has three main commands:

### script

    SchemaZen.exe script --server localhost --database db --scriptDir c:\somedir

This will generate sql scripts for all objects in the database in a
directory structure that looks something like:
```
c:\somedir\
	data
	foreign_keys
	procedures
	tables
	views
	props.sql
	schemas.sql
```

#### Incremental scripting

    SchemaZen.exe script --server localhost --database db --scriptDir c:\somedir --incremental

The first run scripts everything and saves the time of the run in
`c:\somedir\.schemazen-state.json`. Later runs only rewrite the scripts of
objects created or modified since the previous run (according to SQL Server's
`modify_date`), and delete the scripts of objects that were dropped. Data
(`--dataTables` etc.) is still exported in full on every run.

The definitions of unchanged procedures, functions, views, triggers, XML schema
collections and CLR assemblies are not read from the server at all, only their
names. Tables are always read in full, because foreign keys and indexes need
them. If the script of an unchanged object has gone missing from the
directory, that kind of object is read in full once to restore it.

The run time is taken from the database server's clock, not the client's,
because `modify_date` is in the server's local time. It is saved both as
server-local time and as UTC, so changes are not missed when the server's UTC
offset changes between runs (daylight saving time, or moving the server).

If the server, database or `--filterTypes`/`--onlyTypes` differ from the
previous run, everything is scripted again. Types SQL Server keeps no modify
date for (user defined types, roles, users, permissions, props, schemas) are
always rewritten.

### create

    SchemaZen.exe create --server localhost --database db --scriptDir c:\somedir

This will create a database named db from the sql scripts in c:\somedir.


### compare

	SchemaZen.exe compare --source "server=dev;database=db" --target "server=qa;database=db" --outFile diff.sql

This will compare the databases named `db` between `dev` and `qa` and
create a sql script called `diff.sql` that can be run on `qa` to make it's
schema identical to `dev`.


See ```SchemaZen.exe help [command]``` for more information and options on each command.

<br><br>

## Download
The latest release can be downloaded [here](https://github.com/sethreno/schemazen/releases)

## Building
Requires the .NET SDK (any recent version) or Visual Studio. SchemaZen targets
.NET Framework 4.8, which is part of Windows 10 (1903+), Windows 11 and
Windows Server 2022, so the built exe runs there without installing anything.

    dotnet build
    dotnet test
    dotnet build -c Release

A Release build (also from Visual Studio) merges everything into a single,
standalone `dist\SchemaZen.exe` (about 200 KB). Don't copy the `SchemaZen.exe`
from `console\bin`: it needs the DLLs next to it.

## Contributing
Pull requests are welcome and appreciated. See [contributing.md](contributing.md) for guidelines.

## Chat
[![Join the chat at https://gitter.im/sethreno/schemazen](https://badges.gitter.im/Join%20Chat.svg)](https://gitter.im/sethreno/schemazen?utm_source=badge&utm_medium=badge&utm_campaign=pr-badge&utm_content=badge)

