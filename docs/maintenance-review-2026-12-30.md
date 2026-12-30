# Maintenance review — 2026-12-30

## Dependency policy

Update the stable packages compatible with the project's .NET 10 target. Microsoft.Extensions stays on the .NET 10 servicing line (10.0.16); MCP is 2.5.0 and NuGet libraries are 8.0.1. The latest NuGet.Packaging still resolves System.Security.Cryptography.Pkcs 8.0.1 transitively, which restore flagged for GHSA-2fmv-rv2c-59x7 and GHSA-846f-f764-76mx. Pin the serviced .NET 10 package explicitly. Restore must be clean of those advisories.

The xUnit 3.2.2 and Visual Studio adapter 3.1.5 packages are already the latest stable 3.x releases. The tested 4.x upgrade requires switching the project's test runner to Microsoft.Testing.Platform on .NET 10. Keep the existing runner and release workflow instead of including an unrelated test infrastructure migration. MCP 2.5 marks client sampling deprecated; the existing optional AI fuzzy search is kept for compatibility with clients that still expose sampling. Its ordinary keyword fallback remains available.

## Correctness fixes

- Await the tool's async operation before disposing its progress reporter. Previously the reporter could send completion before the download finished and suppress subsequent messages.
- Search comma-separated keywords individually; the first keyword is no longer skipped. Propagate search cancellation through the NuGet search API rather than swallowing it.
- Read a full requested file chunk or EOF, including compressed entries. Treat NUL-containing byte sequences as binary so byte offsets remain meaningful.
- Handle multiple config names for the same source URI without constructing a duplicate-key dictionary.
- Include reference-only assemblies and prefer the reference assembly for a matching assembly name and selected target framework. Reference-only packages with dependencies are not automatically metapackages.
- Preserve declaring type names in metadata and filter nested types whose containing type is not public; compare package types using assembly and CLR metadata names. Include the assembly name in changes.
- Detect removed/added constructors and use the same severity criterion for breaking-change filtering and summaries.
- Build the fixture assemblies as test project dependencies so `dotnet test` from a clean checkout can find them. A package inventory test must not assume a particular expected type is in the first 100 results.
- Avoid passing a null package service to the base class of search tools. Add a non-publishing build/test workflow for PRs.

## Live package smoke test

A comparison of the original and updated server against the same 50 current NuGet packages initially exposed two stale expectations. CsvHelper 34.1.0 already failed on the original code (32 classes versus a historic minimum of 53). Independent PE metadata inspection counted exactly 50 publicly visible type definitions, consistent with the rewritten package API. System.Linq.Async 7.0.1 exposes six public type definitions in the implementation assembly but only four (two classes) in its net10.0 reference assembly. The updated result intentionally uses the latter. The smoke expectations now reflect the actual compile-time API instead of treating internal implementation types or historical APIs as required.

## Refactoring judgment

Keep the metadata reader and comparer as cohesive units for now. Their size reflects the C# metadata surface, not by itself a reason to split them. The next useful separation, if source features expand, is the source configuration/resolution logic from the NuGet package service: it can be tested independently of network and archive operations. Do not introduce a second provider abstraction just to reduce class size.

API comparison is a best-effort metadata comparison, not a complete binary compatibility analyzer. In particular, full nested generic signature formatting, type forwarders, explicit target-framework selection, property accessors and runtime-specific assets are separate work. Avoid promising that every possible compatibility change is detected. No release or package publication is part of this maintenance change.
