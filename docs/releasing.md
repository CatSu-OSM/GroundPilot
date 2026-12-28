# Publishing a preview

1. Run the regressions and applicable interactive gates for the candidate commit. Keep the acceptance report with the source.
2. Push the development branch and wait for its Windows CI run. Verify the run's head SHA matches the intended release commit.
3. Download the ZIP and checksum from that run. Verify the archive SHA-256 against the checksum. Open `SOURCE.txt` in the ZIP and verify `checkout=clean` and the exact commit ID. CI smoke-tests the package before upload.
4. Check that the version tag is unused. Create the prerelease with GitHub CLI using `--target <full-commit-id>`, the two verified assets and release notes, or create a new tag at that exact SHA and use `--verify-tag`. Check the published tag resolves to the same SHA and verify the downloaded asset hash.

Local packaging uses `./scripts/publish.ps1 -RequireClean`. The script stages the portable folder and ZIP, verifies every manifest entry in both, and moves the result into the versioned destination after validation. It refuses to overwrite an existing package directory. A development build from a modified working tree carries `checkout=working-tree` and is unsuitable for release.
