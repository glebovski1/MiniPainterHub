# Verify resolved dependencies

The older transitive Microsoft.Bcl.Cryptography dependency required a central pin. Check the resolved transitive packages after restore and verify the runtime used by the framework-dependent app separately from the package audit.
