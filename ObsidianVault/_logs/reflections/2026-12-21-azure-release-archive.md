# Release archive retry check

With simulated storage and the recovered 599-file package, a denied manifest upload left no deployable directory. The retry reused the verified ZIP and uploaded only the missing manifest. Both the release and rollback downloads matched the originals.

This checks the workflow commands and recovered package locally. The deployment identity still needs an authorized live access check. Archive retention and an isolated restore remain open.
