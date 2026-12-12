# Historical Protobuf contracts

Captured from the five .proto files at original baseline bbffe033a85e5b4b6f65e127bd01efef72ffa703, not from the mutable working source. Tests compare normalized records against generated FileDescriptorProto objects from the actual production Lively.Grpc.Common assembly.

Each file contains ordinal-sorted pipe-delimited records:
- syntax, package and imported schema names
- service and RPC full names, input/output full names, client-stream/server-stream/deprecated flags (0/1)
- message full names
- field containing message, number, source name, cardinality label, scalar or fully qualified message/enum type, deprecated and proto3-optional flags
- enum full names and numeric value/name pairs

Order is intentionally ignored. Compiler-specific source paths and generated CLR names are not part of the fixture. The baseline has no nested message/enum, oneof, extension or reserved declarations; tests require explicit review if introduced. Not an exhaustive descriptor encoding or network transport test; does not assert JSON aliases, every option, binary message roundtrips, endpoint security or runtime gRPC behavior. Strict snapshot changes, including compatible additions, require deliberate review; never regenerate blindly to hide a regression. Preserve retired identifiers through reserved declarations when appropriate.

Inventory: 5 services, 37 methods, 31 unary / 6 server-streaming, 33 messages, 175 fields, 26 enums, 122 enum values, 5 deprecated fields and 1 deprecated RPC.
