# packetland

random shi just ignore

dotnet run --project src/PacketLand.Server

dotnet run --project src/PacketLand.Client -- --roles Client,Router,Firewall,Dns

dotnet run --project src/PacketLand.AttackerCli

fixtures

dotnet run --project src/PacketLand.Client -- --roles Client --use-fixtures

dotnet run --project src/PacketLand.Client -- --roles Client,Router,Firewall,Dns --use-fixtures

dotnet run --project src/PacketLand.AttackerCli -- --use-fixtures

dotnet run --project tools/GenerateFixtures

test

dotnet test

dotnet test tests/PacketLand.Core.Tests
dotnet test tests/PacketLand.Server.Tests
dotnet test tests/PacketLand.ClientCore.Tests
dotnet test tests/PacketLand.AttackerCli.Tests

dotnet build              
dotnet clean
dotnet build -c Release

Default (port 5000, seed 42, autostart)
dotnet run --project src/PacketLand.Server

Custom port
dotnet run --project src/PacketLand.Server -- --port 5001

Custom seed (determinism)
dotnet run --project src/PacketLand.Server -- --seed 7

Dump snapshots to a folder (1 Hz, for fixture comparison)
dotnet run --project src/PacketLand.Server -- --dump-snapshots fixtures/dump

Real TCP (default)
dotnet run --project src/PacketLand.Client -- --roles Client

Multiple roles
dotnet run --project src/PacketLand.Client -- --roles Client,Router

Fixture mode
dotnet run --project src/PacketLand.Client -- --roles Client --use-fixtures

All 4 roles offline
dotnet run --project src/PacketLand.Client -- --roles Client,Router,Firewall,Dns --use-fixtures

