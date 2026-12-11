# Installing a prebuilt Miningcore release

## Unreleased (after v0.4.0-rc.3): December 2026 security update

Before deploying a build containing the December update, install .NET and ASP.NET Core
10.0.16 or later within .NET 10 on the service host. Source builds require a serviced SDK.
Microsoft's build uses 10.0.405, and the supported Ubuntu 1xx SDK starts at 10.0.116.

**Ubuntu deployment gate.** On 10 December 2026 the Ubuntu 24.04 and 26.04 CI hosts still
provided frameworks below 10.0.16 after the Canonical package upgrade. The packaged service
uses `/usr/bin/dotnet`. Before stopping the running pool, check the intended service host with
`dotnet --list-runtimes` and require the staged release's published dependency smoke to pass
under that host. If APT still falls short, defer deployment or follow the
[verified private runtime and systemctl edit procedure](dependency-security.md#deployment-when-distribution-packages-lag).

From the extracted release directory, set `DOTNET_HOST` to the absolute dotnet path in the
effective service unit. Use a staging path the service user can traverse and read. From its shell run:

```sh
./scripts/release/check-runtime.sh . "$DOTNET_HOST"
```

From an administrator shell, use `sudo -u miningcore ./scripts/release/check-runtime.sh . "$DOTNET_HOST"`
with your configured service account.

Update existing units to `RestartPreventExitStatus=74 78 150` and run `sudo systemctl daemon-reload`.
Exit 150 means the Linux .NET host could not load a required framework.

## v0.4.0-rc.3 highlights

RC.3 makes idle-worker disconnects distinguishable from broadcast failures, bounds
socket retention after observed peer EOF without abandoning owned share accounting,
and checks restricted PostgreSQL logins before provisioning. The SDK and ASP.NET
container base digests were refreshed at the same versions. There is no new
schema migration for an already commissioned RC.2 database and no new configuration
key. Follow the [RC.3 upgrade and soak checklist](upgrade-v0.4.0-rc.3.md).

<a id="unreleased-after-v040-rc2-restricted-postgresql-operator-provisioning"></a>

## v0.4.0-rc.3: Restricted PostgreSQL operator provisioning

Before enabling a wallet operator or payout-recovery login, run the
[restricted-role preflight and atomic grant procedure](operator-schema-privileges.md).
Existing RC.2 archives do not contain the new check. Stage it from a verified revision
that does; never skip it after a restore. This is an operator step, not an automatic
migration or a change to runtime grants.

Existing dedicated logins created with the old default INHERIT must be updated to
NOINHERIT inside the reviewed provisioning transaction. Keep existing credentials.
Acceptance rejects local or shared object ownership (including database ownership),
memberships in either direction, and grant options within the scope of the
[operator runbook](operator-schema-privileges.md). Review inherited access before
the change; a refusal rolls it back.

<a id="unreleased-after-v040-rc2-stratum-idle-worker-diagnostics"></a>

## v0.4.0-rc.3: Stratum idle-worker diagnostics

Expected idle evictions now log once at Info instead of producing a generic broadcast Error.
Keep alerts for unexpected `PoolBase.ForEachMinerAsync` errors; they now include the server
connection ID. To monitor idle evictions independently, use the best-effort `idle-timeout` outcome of
`miningcore_stratum_admission_total`. The timeout and banning policies are unchanged.
See [miner and share checks](troubleshooting.md#miner-and-share-checks).

<a id="unreleased-after-v040-rc2-stratum-peer-shutdown"></a>

## v0.4.0-rc.3: Stratum peer shutdown

If a peer closes its sending side while a request is still completing, Miningcore
now gives the socket five seconds to drain before closing it. In-flight share
accounting and the corresponding admission slot remain owned until work finishes.
See [peer shutdown and admission](stratum-connection-admission.md#after-a-miner-closes-its-sending-side).

## v0.4.0-rc.2 highlights

RC.2 adds database-wide wallet payout admission, guided ownership recovery and
durable PPS share acknowledgements. It also changes custodial block confirmation,
relay backpressure and native hash capability checks. **Upgrading is not a
binary-only replacement for wallet payout managers.** Start with the
[RC.2 operator checklist](upgrade-v0.4.0-rc.2.md) for fresh installations,
RC.1 upgrades, or a direct upgrade from stable v0.3.0.

The runtime floor is serviced .NET **and** ASP.NET Core 10.0.15. The candidate
includes updated NBitcoin/Altcoins/Secp256k1, Npgsql 10, Newtonsoft.Json.Schema,
AutoMapper, Polly and protobuf-net dependencies. These ship with the build;
operators should not replace individual DLLs. Bitcoin II explorer links were
updated; a link change does not change network consensus or payout eligibility.

<a id="emergency-wallet-control-protocol-2"></a>

## v0.4.0-rc.2: emergency wallet control protocol 2

Wallet batch completion now requires the PostgreSQL session that admitted it,
identified by both backend PID and start time. Replacement runtime sessions cannot
clear an unresolved batch using readable identities and a reacquired advisory lock.
Pre-release protocol-1 installations need the [coordinated protocol-2 migration](emergency-wallet-stop.md#upgrading-a-pre-release-protocol-1-installation);
new binaries reject the old protocol. Preserve all history and reconcile outstanding
legacy batches explicitly before resuming.

The PostgreSQL connection policy preserves Npgsql 10's preferred GSS encryption when
TLS is optional, including omitted TLS configuration. Mandatory TLS modes disable
GSS encryption so certificate policy cannot be bypassed and plaintext fallback is
impossible. See the [transport policy](postgres-tls.md); optional modes still do not
guarantee encryption.

<a id="rc2-payout-pause-deployment-and-rollback-warning"></a>

## v0.4.0-rc.2: payout pause deployment and rollback warning

**RC.1 ignores `paymentProcessing.paused` and can resume wallet payouts with that flag present.**
Before starting any paused service, stop and inventory every wallet-capable process, verify the
exact selected binary and configuration with the [pre-start check](database.md#restart-only-payout-pause),
and retain the incident record. Do not roll back a paused configuration to RC.1. This release
rejects unknown cluster `paymentProcessing` fields so future controls cannot silently disappear
on rollback to this version. Property names **inside** this object are case-sensitive: use `enabled`,
`interval` and `paused`, not `Enabled`, `Interval` or `Paused`. Correct unknown, misspelled or
incorrectly cased fields before upgrading. A root-level `paused` or pool-level
`paymentProcessing.paused` is rejected, including casing variants. Active merged-mining parent and
auxiliary payment switches cannot be disabled through either individual or bulk API routes;
stop and reconfigure through a controlled restart.

The pause stops this process's wallet payout manager, reconciliation and retention; it does not
stop another node or direct Bitcoin SOLO coinbase rewards. Keep mining stopped if all on-chain
rewards must stop. Payment-toggle API calls return 409 while paused; resuming requires a controlled
restart. `miningcore_payout_processor_paused` and five-minute console/log warnings expose a
configured local processor that remains paused. Automatic ownership-recovery prompts are suppressed;
the explicit recovery command remains available, subject to its existing runtime and ownership checks.


GitHub Releases provide two tested, framework-dependent Linux x64 builds: a primary **Ubuntu 26.04**
archive and a separately compiled **Ubuntu 22.04 compatibility** archive. The release container is
built from the Ubuntu 26.04 archive. Each archive saves compilation time, but still requires the
.NET 10 ASP.NET Core runtime and Miningcore's native runtime libraries.

Use only the archive matching the host release. Native libraries built on Ubuntu 26.04 can require
a newer glibc and are not represented as compatible with Ubuntu 22.04 or 24.04. Ubuntu 24.04 remains
a tested source-build target through `build-ubuntu-24.04.sh`. Windows and other Linux distributions
are likewise not represented as binary-compatible by these archives; use the source-build guide in
the root README for those environments.

| Ubuntu host | Supported deployment path |
| --- | --- |
| 26.04 LTS x64 | Primary release archive, primary container, or source build |
| 24.04 LTS x64 | Tested source build; do not use either prebuilt archive |
| 22.04 LTS x64 | Compatibility release archive or source build |

Linux native builds require **x86-64-v2 plus AES-NI and PCLMULQDQ**. They use a
fixed compiler baseline instead of inheriting AVX-512 or other optional features
from the release runner. See [native CPU portability](native-cpu-portability.md)
for the SIGILL investigation, runtime-dispatch policy and regression checks.

<a id="unreleased-after-v040-rc1-guided-payout-recovery-and-timestamp-setup"></a>

## v0.4.0-rc.2: guided payout recovery and timestamp setup

Wallet payout admission now requires the separate, initially paused
[database emergency wallet control migration and coordinated rollout](emergency-wallet-stop.md).
Deploy all wallet-capable binaries before relying on it. Older versions ignore the
marker; rollback requires coordinated shutdown and wallet reconciliation.

This release also introduces **breaking PPS acknowledgement and relay behavior**, independent
of the wallet pause:

- Positive PPS Stratum responses wait for a committed receipt/liability or an authenticated,
  force-flushed recovery journal. PPS relay senders require their own recorder, share partitions
  and the same accounting database as receivers. Transport publication is not financial durability.
- Enabled pools configured for PPS require a bind-mode sender and a `sharedEncryptionKey` of at
  least 32 characters on the sender and every receiver endpoint, even with payment processing
  disabled. PPS connect mode is rejected; external transport protection does not bypass this check.
  Even an existing long key is refused if it starts with `CHANGE_ME` or `REPLACE_`
  after trimming, regardless of case. Rotate matching keys on both ends before restarting.
  Non-PPS relays warn about those prefixes at startup without refusing the configuration.
- **Every relay sender, including PPLNS/PROP, fail-stops** on oversized/invalid serialization,
  local queue saturation or publisher failure. Limits are 4,096 messages / 16 MiB queued payload,
  1 MiB per frame, 128-message native PUB/SUB high-water marks and a 128-message receiver queue.
  Smaller native buffers can increase best-effort ordinary-share loss during bursts, affecting
  PPLNS/PROP weighting. An empty sender queue is not delivery confirmation.
- Rotate the shared key during upgrade if older logs containing the publisher's CURVE public
  key exist. That key plus network reachability allows subscription to private share metadata;
  CURVE does not supply a subscriber allowlist. Restrict listeners and protect retained logs.
- Monitor all six `miningcore_share_relay_queue_*` pressure/rejection series, receiver share
  rates and database/recovery health separately. The [relay guide](share-relays.md#bounded-transport-fail-stop-and-monitoring)
  names the exact series and provides a PPS submission-latency alert example.
- Pearl assigns its canonical source before its first receipt commit. Relay copies preserve
  financial identity, including old null-source receipts, without modifying shared share objects.
- Equihash caches are revalidated on the next admitted payout after a conclusive unsupported
  method/argument response. Unknown wallet outcomes never enable an automatic fallback or retry.
  No-argument probe results expire after 15 minutes; the argument-bearing privacy probe
  expires after 24 hours, including unsupported results, so a wallet
  upgrade can enable native functionality without a configuration change. Expiration is checked
  only inside admitted payout work. A second consecutive invalidation raises a payout failure
  notification, with at most one reminder per 24 hours. Only a successfully recorded payout
  resets the alert streak; skipped, unfunded and rejected cycles preserve it.
  Restart Miningcore after upgrading the wallet daemon to adopt new capabilities immediately.
  Follow the [coordinated stop and reconciliation procedure](emergency-wallet-stop.md#coordinated-installation-upgrade-and-rollback);
  a restart does not clear uncertain payouts or authorize resubmission. Without a restart,
  newly supported privacy arguments may take up to 24 hours to be detected, during which
  a ZIP 317 wallet can conclusively reject legacy fixed-fee payments.
  Native shielding also stops the payout cycle on response loss, missing operation/transaction
  identifiers, unavailable results or unknown statuses. Operators must reconcile uncertain
  shielding before releasing the retained payout admission.
  Privacy-policy-capable wallets choose their conventional fee; the balance precheck reserves
  5,000 zatoshis times `max(2, recipients + 1)` for a page (0.00255 ZEC for 50 recipients).
  This output/change estimate can still be exceeded by input selection. Fees rise with page size;
  legacy wallets retain the explicit 0.0001 fee. See [ZIP 317](https://zips.z.cash/zip-0317).

Review the [relay upgrade procedure](share-relays.md#required-pps-transport-protection-and-upgrade)
before resuming admission. Live wallet evidence covers the pinned versions in the
[compatibility matrix](../scripts/test-lab/README.md#wallet-compatibility-matrix); other versions
still require deployment validation. These changes do not recall already admitted wallet work.

AutoMapper is updated to 16.3.0 for the constructor and runtime-mapping recursion
vulnerabilities GHSA-6vhm-j9h7-f9gh and GHSA-gpwp-5797-mjff. Dependency vulnerability
checks remain enforced; see the [dependency security record](dependency-security.md).

Follow these steps during RC.2 deployment.
Normal upgrades must preserve ownership markers and financial records.

Standalone recovery enforces the same patched runtime policy as normal startup. Runtime-policy
failures now exit with operator-required status 78 so the packaged service does not restart-loop
until the installation is repaired, including malformed managed dependencies detected by the guard.
Recovery audit warnings always reach the standalone or foreground recovery console, including
when the copied service logging threshold is `error`, `fatal` or `off`. Foreground startup restores
the configured service logging after recovery. Both recovery paths disable service log-file targets:
the release line does not appear in `miningcore.log`. Preserve the console receipt and retain the
protected database audit row as the durable record; central service-file collection alone is
insufficient. See [recovery evidence retention](database.md#guided-payout-ownership-recovery).
An audit owner can rerun the migration after
temporary application membership and database `CREATE` have been revoked when the required
index and protected schema already exist; malformed indexes still fail validation.

### Guided recovery migration matrix

| Existing deployment | Before enabling the new guided release |
| --- | --- |
| Existing ownership tables, no audit migration | Stop every payout manager, take a restorable full backup, and apply the candidate's `add_payout_recovery_audit.sql` as a separate administrator using the application's ownership schema/search path. |
| Earlier guided recovery build with an audit table in `public` or another application-owned schema | Reapply the updated audit migration. It moves history into an administrator-owned `miningcore_audit_<ownership-OID>` schema, preserves receipt UUIDs and replaces direct INSERT access with restricted function execution. |
| Logical restore or move to a new database/server | Preserve object owners/ACLs and all old audit schemas, rerun the audit migration for each ownership schema using its search path, and verify every new recovery endpoint before service activation. Migrating one schema can retire all obsolete endpoints but only creates that schema's replacement. Follow the post-restore backup drill. |
| Earlier build already using `miningcore_audit_<ownership-OID>` | Reapply the updated audit migration to install the backend advisory-lock check, explicit `pg_catalog, pg_temp` function search path and automatic retirement of obsolete administrator-owned append endpoints. Existing receipt rows remain unchanged. |
| New empty database using this candidate | Import this candidate's `createdb.sql` once; it includes protected audit storage. Never import it over an existing database. |
| Legacy `timestamp without time zone` shares with no explicit timestamp setting | Set `persistence.postgres.enableLegacyTimestamps` to `true` before starting the candidate. Use `false` for the modern `timestamptz` schema; verify the actual current schema first. |

Without the audit migration, clean startup still works but guided release refuses to clear an owner.
Install it during the upgrade rather than discovering the missing permission/storage mid-incident.
Keep administrator ownership of the audit schema and include it in backups. Validate table/role
permissions, preserve `RestartPreventExitStatus=74 78` and the actual-cluster PostgreSQL ordering,
reload the unit and verify fresh ownership acquisition on clean startup. See the
[guided recovery and audit procedure](database.md#guided-payout-ownership-recovery) and
[post-restore checklist](database.md#payout-recovery-after-a-logical-restore).

RC.2 deployment acceptance also requires the isolated
[cross-cluster restore rehearsal](database.md#cross-cluster-release-acceptance), including destination
role/permission checks and explicit resolution of historical-endpoint exceptions. Choose dedicated
recovery credentials where production requires stronger separation; terminal confirmations alone
are not authentication. Preserve the rehearsal evidence separately from CI and wallet reconciliation.
For that configuration, reapply the [dedicated-login grants](database.md#dedicated-recovery-identity-and-permissions)
and require its automated permission check to pass after every migration/restore before activation.
The check rejects excessive audit privileges and administrative recovery identities as well as missing
grants. Guided inspection now keeps protection before prompting when the login lacks audit append
access, directing intentionally restricted service logins to the dedicated recovery identity.

When multiple failures occur, process exit status uses precedence **74 > 78 > ordinary failure**.
An earlier retryable failure therefore cannot mask a later condition requiring operator recovery.

Timestamp auto-detection no longer attempts to change Npgsql's cached mode after opening a
connection. A legacy or indeterminate current schema without an explicit setting stops with exit
78 and a configuration remedy; systemd does not retry it. Explicit settings take effect before the
first connection, including standalone recovery. After correcting the configuration, use
`systemctl reset-failed miningcore` and start the service. This change does not convert timestamps
or require clearing payout state. The two-minute recovery limit is per idle prompt, and scripted
TTY startups can use `--no-payout-recovery-prompt`; it cannot be combined with standalone recovery.

<a id="upcoming-v040-rc2"></a>

## v0.4.0-rc.2: runtime and compatibility

> **Upgrade .NET before installing RC.2.** Normal Miningcore startup now requires both
> .NET and ASP.NET Core **10.0.15 or later in .NET 10**. As of 11 November 2026, normal Canonical
> APT upgrades on Ubuntu 24.04 (`noble-security`) and 26.04 (`resolute-security`) provide 10.0.15;
> upgrade both frameworks and verify the installed versions. This covers 24.04 and 26.04 only;
> check 22.04 hosts separately. Upgrade and verify each production host. Older 10.0.14 packages
> still fail the requirement.
> The packaged service uses `/usr/bin/dotnet`; installing a private SDK for a
> build does not change that service. Verify the service's selected host and published dependency
> smoke before upgrading, or defer deployment. See the
> [distribution-lag procedure](dependency-security.md#deployment-when-distribution-packages-lag)
> for a separate serviced runtime and the required systemd override.

### Selected .NET and PKCS runtime requirements

New framework-dependent publishes declare serviced runtime minima and refuse hosts below
the shared policy floor for that release (10.0.15 in RC.2). Install both serviced
frameworks before upgrading Miningcore; a distribution package may lag behind this floor.
Normal startup checks the actual Core runtime, ASP.NET assembly and PKCS even if an operator
lowers the runtimeconfig requirements. A direct PKCS package reference alone does not guarantee
that its DLL is shipped or selected: SDK publish conflict resolution can use the shared framework.
See [published dependency and runtime acceptance](dependency-security.md#published-dependency-and-runtime-acceptance)
for the release, Windows and container checks and production verification steps.
Startup also enforces the reviewed PKCS package minimum embedded at build time. Read-only
share-recovery verification can warn and proceed on an older host using the documented offline
procedure; normal services and incident acknowledgement still refuse that runtime. See
[distribution lag and deployment](dependency-security.md#deployment-when-distribution-packages-lag)
for the isolated-runtime alternative, maintenance window and rollback requirements, and
[offline incident diagnostics](dependency-security.md#read-only-incident-diagnostics-on-an-older-host).

Self-contained builds and publishes are now explicitly rejected. Deploy the framework-dependent
application with serviced .NET and ASP.NET Core shared runtimes. The policy versions are minimums
for those shared runtimes; bundling a runtime requires a separately reviewed servicing policy and
release validation.

### Blake2b argument and keyed-runtime validation

Blake2b now rejects oversized keys and unsupported output sizes in managed code.
The source-built Linux export aborts on native errors instead of returning
unwritten output as a hash. The bundled Windows DLL is unchanged; the native
abort-on-error guarantee does not apply to that binary. Its source-built
replacement is tracked in [issue #276](https://github.com/NINJAK1DD/miningcore/issues/276).

Kaspa-family pools requiring keyed Blake2b now check the runtime before daemon
configuration and report the affected pool ID on failure. This includes KAS and
SPR, which could otherwise retry initial jobs indefinitely. The legacy Windows
DLL ignores keys: earlier KAS/SPR operation on it computed the wrong header hash,
so locally accepted shares were not evidence of correct network work. Block
rejection follows from that code-path analysis; it was not tested against a live
node using the legacy DLL. Use a runtime that passes the keyed capability tests.

Digest retains its own guard, throwing `InvalidOperationException` for an
unsupported keyed runtime. Unkeyed hashing is unchanged.
A malformed direct unmanaged call to the patched Linux export can terminate all pools in the host;
see the [Blake2b argument contract](native-cpu-portability.md#blake2b-argument-contract).

### Native Blake3 startup validation

Alephium, Xelis and the AIX/CAS/HTN/KLS/CSS/NTL/NXL/PUG/PYI/WALA Kaspa variants
now reject startup before daemon configuration if `libmultihash` lacks a working
`blake3_export`. This includes Pyrin's post-fork dependency. Custom coin templates
selecting the `blake3` hasher also require the capability before hasher activation.
Bitcoin-family managers resolve all six hasher slots before daemon configuration,
including nested and optional compositions, and attach the current pool ID to
cached capability failures from shared templates.
The check runs in the shared Bitcoin-template base, covering Handshake, Nexa,
Satoshicash and Progpow as well as Bitcoin and merged-mining managers.
Malformed custom hasher definitions, such as unknown names or invalid constructor
arguments, now stop pool startup during this preflight instead of failing and
being retried during job updates. This includes optional and proof-of-stake slots
even when the current chain does not use them. Correct the template before restarting.
The bundled Windows DLL does not provide this export: affected Windows pools now
fail at startup instead of failing when shares or candidates require Blake3.
Deploy a supported, source-built Linux runtime for these pools; this change does
not add native Windows support. Other Kaspa variants remain unaffected.

The once-per-process self-test checks keyed and unkeyed inputs at block and chunk
boundaries, including a 16,385-byte input that exercises wide SIMD batches on the
actual CPU. Release portability tests also exercise that input under constrained
QEMU CPU models. Xelis separately requires its v1 and v2 proof-hash exports and
known-answer tests. Missing Blake3 is reported by name; unexpected managed probe
failures retain pool context without exposing raw diagnostic text. Fatal native
failures are not converted to ordinary missing-capability errors.

Restart after replacing the native library. Validate the packaged runtime before
deployment; passing startup vectors is not certification of an arbitrary native
binary or of every possible input. Mining targets, share accounting and payouts
are unchanged.

### Custodial coinbase confirmations

Bitcoin-family custodial rewards now require both wallet maturity (`generate`) and
the effective `minimumConfirmations` before confirmation, balance allocation and
subsequent payout eligibility. Pool overrides take precedence over the coin template;
the family fallback remains 102. Operators using a higher override will now wait for
that full threshold even if their wallet reports the reward spendable earlier.

Malformed or contradictory wallet evidence stays pending. Settlement also verifies
the active block's hash, height, confirmation depth and first transaction through
`getblock`; RPC proxies must allow that lookup. Pending progress is capped at 99.9%
until every settlement condition passes. Wallet-index lag does not orphan an active
reward. BTC direct-coinbase SOLO settlement is unchanged.
Newly orphaned custodial rows reset confirmation progress to zero, so API consumers
do not display historical pending progress for an orphan. Existing terminal rows
are not migrated, and post-commit orphan notification behavior is preserved.

Effective confirmation thresholds of zero or below now reject pool startup with a
clear configuration error after template assignment and before Stratum listener
reservation when both cluster and pool payment processing are enabled. Stratum-only
or share-relay nodes do not reject an unused payout threshold. Bitcoin BLAKE2b's
separate maturity policy still permits zero operator delay and always enforces
network maturity plus one confirmation. Shared payout-handler configuration retains
a second defensive check.
The startup gate also skips a share-relay sender without PostgreSQL even when
payment flags are enabled, matching whether the payment processor actually starts.
Invalid or unavailable observations preserve the last
trustworthy pending progress; unchanged observations no longer publish progress
events. All unverifiable custodial reward paths warn once per distinct fixed reason
in each episode, and send a financial/security admin alert after 30 minutes,
with daily reminders until recovery, including an active block whose
coinbase never appears in the pool wallet. The grace tracker is in memory and resets
on process restart. Alert subjects now use `[pool] block reconciliation delayed`
instead of `[pool] merged-mining block reconciliation delayed`.

Thrown RPC transport/decoding failures participate in this tracking; shutdown
cancellation and unexpected programming errors still propagate. An ordinary short
wallet-index delay can produce one warning and then recover without an admin alert.
Immature observations preserve the recorded candidate reward instead of replacing
it with the wallet's zero top-level credit. Mature zero-value rewards remain pending.
Before allocating a custodial reward, the payout transaction also compares the
locked row's original identity with the classification input; changed hash, coinbase,
miner or other immutable evidence requires reclassification instead of stale credit.
Classification logs describe eligibility; successful custodial confirmation is logged
only after database commit. Alert episodes use stable pool/row identities so claim
and merged-parent type normalization neither restarts the grace period nor leaks an
old episode.
Committed amounts use the same precision and coin symbol as classification logs.
Debug payout-manager logs report classification record count and elapsed time for
commissioning backlog monitoring; they do not imply a successful settlement.

Blocks unknown to the configured node are no longer automatically orphaned. A node
resync, replacement or pruned stale block can therefore leave an ordinary reward
pending indefinitely, with an alert and continued RPC retries. Only affirmative
inactive-chain evidence permits orphaning in these wallet-missing/disagreement paths.
The [compatibility inventory](custodial-source-compatibility.md) records routed
families, recovered upstream links and unresolved historical sources; it does not
claim live certification of every template.

This change does not reconcile previously credited rewards or reverse completed
payments after a reorganisation. No database migration or manual block-row rewrite
is required. See the [policy and validation record](custodial-confirmation-policy.md).

## Using this guide

If this replaces an existing .NET 6 deployment, first follow the dedicated
[.NET 6 to .NET 10 migration guide](dotnet-6-to-10-migration.md). Do not treat the clean-install
commands below as an instruction to overwrite a live configuration or database.

Use this guide by task:

| Task | Start here |
| --- | --- |
| New installation | [Choose a version](#choose-a-version) |
| Upgrade or rollback | [Upgrade or roll back](#upgrade-or-roll-back) |
| Container deployment | [GitHub Container Registry image](#use-the-github-container-registry-image) |
| Install or upgrade to v0.3.0 | [v0.3.0 highlights](#v030-highlights) |
| Upgrade to RC.3, rehearse or soak | [RC.3 operator checklist](upgrade-v0.4.0-rc.3.md) |
| Upgrade RC.1 or v0.3.0 to RC.2 | [RC.2 operator checklist](upgrade-v0.4.0-rc.2.md) |
| Upgrade v0.3.0 to v0.4.0-rc.1 | [RC.1 upgrade guide](upgrade-v0.4.0-rc.1.md) |
| Existing v0.1.0 operator | [v0.2.0 highlights](#v020-highlights) |
| v0.2.0 `SOLO`/`SOLO` merged-mining failure | [v0.2.1 hotfix](#v021-hotfix) |
| Enable Bitcoin-family PPS | [PPS operator guide](pps.md) |
| Prepare an existing database for default Bitcoin direct-coinbase SOLO | [Direct-SOLO database migration](bitcoin-direct-solo.md#database-migration) |
| Runtime behavior changes | [Operational and compatibility changes](#operational-and-compatibility-changes) |
| Review or rotate credentials exposed by earlier debug logs | [PostgreSQL credential-safe diagnostics](#v040-rc1-postgresql-credential-safe-diagnostics) |
| Review historical RPC Trace/WebSocket Debug exposure | [Credential-safe RPC diagnostics](#v040-rc1-credential-safe-rpc-transport-diagnostics) |
| Review historical full configuration dumps and the null-output bug | [Credential-safe configuration dumps](#v040-rc1-credential-safe-configuration-dumps) |
| Release maintainer | [Maintainer release procedure](#maintainer-release-procedure) |
| Interrupted publication | [Recover an interrupted publication](#recover-an-interrupted-publication) |

For a failed live deployment, begin with the [troubleshooting guide](troubleshooting.md) rather than
copying a recovery command from the maintainer section.

## v0.4.0-rc.1 highlights

`v0.4.0-rc.1` is the first candidate for v0.4.0, collecting the changes after
v0.3.0. Use controlled staging and the
[upgrade/commissioning guide](upgrade-v0.4.0-rc.1.md) before moving live miners or funds.
Runnable installation examples select the published stable version. Select this
candidate only if its release page and required assets are available.
The latest stable baseline remains v0.3.0 until a newer stable release is published.

- Preserve BTC direct/custodial SOLO and LTC/DOGE SOLO/SOLO operation while fixing
  work publication, difficulty negotiation, immutable candidate credit and recovery.
- Validate SMTP and daemon TLS, remove credential-bearing diagnostic output,
  bound Stratum admission and retain financial failure/reconciliation evidence.
- Support the reviewed BTCB2B/Knots 29.4.3 rolling maturity contract in the separate
  Bitcoin BLAKE2b family. DATUM pool/server support is not included.
- Correct Xelis v1/v2 targets and native verification; unsupported algorithms fail
  closed. This does not certify current-mainnet Xelis v3.
- Add opt-in Pearl mining/Oyster payouts with a separate worker bundle and a
  narrowly certified Ubuntu 26.04 lane; ordinary packages do not include that bundle.
- Add an explicit, administrator-controlled PPS arithmetic transition; existing
  liabilities remain unchanged and version 1 is not enabled automatically.

### Upgrade boundary from v0.3.0

Unchanged canonical BTC SOLO and LTC/DOGE merged SOLO/SOLO pools need no new SQL
solely for this application upgrade when their v0.3.0 prerequisites are installed.
Preserve pool IDs, beneficiaries and the existing `soloCoinbasePayout` choice.
Existing PPS or pooled merged accounting requires the new arithmetic schema even
when keeping version 0; Pearl requires additional tables. Use the
[migration matrix](upgrade-v0.4.0-rc.1.md#database-migration-matrix), not a new-install schema.

Review explicit SMTP `tlsMode`, notification activation, daemon certificate trust,
PostgreSQL timeout/TLS syntax, NAT/nginx/PROXY attribution and connection quotas.
Old configuration can now be rejected deliberately. Ubuntu 22.04 remains supported
through its source build and matching compatibility archive; .NET 10 remains the
framework. Source operators must rebuild the complete native/managed installation;
archive operators must replace it with the complete verified archive for their host.
Both require the documented CPU baseline. Do not substitute the Ubuntu 26.04 archive on an older host.

The detailed entries below describe this candidate. Dated evidence and historical
release sections retain their original scope; none establishes a new mainnet
financial cycle for this RC.

<a id="unreleased-after-v030-ipv6-admission-quotas-for-all-pools"></a>

## v0.4.0-rc.1: IPv6 admission quotas for all pools

All pool families now group IPv6 clients by /64 for connection rate and concurrent
connection quotas. Pearl also uses this grouping for proof-upload quotas. Miners
sharing a provider's /64 share one quota even when they are different customers.
Review capacity for hosting providers and mining fleets before upgrading.

Set `pools[].connectionAdmission.ipv6PrefixLength` to `128` to preserve the previous
exact-address quota behavior; values from 0 through 128 are supported. This option
changes quota grouping only: client identity, trusted proxies and bans still use
exact addresses. IPv4 behavior is unchanged. See [connection admission configuration](stratum-connection-admission.md).

<a id="unreleased-after-v030-pearl-mining"></a>

## v0.4.0-rc.1: Pearl mining

PRL is available through the dedicated Pearl pool family, with pinned integer V3
PearlHash verification/proving, durable candidate recovery and Oyster payouts.
The certified lane is source-built Ubuntu 26.04 glibc x64 with SRBMiner-MULTI
3.7.3 and Pearl/Oyster 1.5.5. Other platform/miner combinations are not certified.

Install the separately built, checksum-verified Pearl worker bundle when publishing
with `-p:PearlWorkerBundle=/absolute/bundle`. Ordinary archives without that bundle
cannot start a Pearl pool. Before enabling PRL on an existing database, apply the
existing durable share-accounting migrations and `migrations/add_pearl_candidates.sql`
as the schema owner, then grant the application its normal table DML privileges.
Back up the database/recovery journal and Oyster wallet together before upgrading.

Use the [Pearl deployment and recovery guide](pearl-development.md),
[TLS pool example](../examples/pearl_pool.json) and recorded certification evidence.
Payouts support PPS plus custodial SOLO, PPLNS and PROP; uncertain sends and settled reorgs
hold further payments until transaction or operator reconciliation completes.
Pearl PPS commits verified-share liabilities atomically with durable admission,
independently of later block outcomes. Both shared arithmetic versions are supported.
Provision a spendable reserve and enable both payment-processing switches before
accepting PPS work. See the [four-scheme setup guide](pearl-pool-guide.md#6-choose-and-configure-a-reward-scheme).

<a id="unreleased-after-v030-xelis-difficulty-targets"></a>

## v0.4.0-rc.1: Xelis difficulty targets

Xelis block targets now follow the daemon's exact unsigned 256-bit integer
division and big-endian byte order, including difficulty 1 and full-width
targets. RPC difficulty remains exact even beyond double precision. Malformed
or out-of-range values fail before new work is announced. Existing share and
payout policies are retained; candidate classification and its target-derived
credit ceiling now follow the corrected target. No database migration is needed.
Zero-valued proof hashes remain valid block candidates without division by zero;
their stored credit remains finite and capped by the issued assignment and target.
Malformed or truncated submissions return a controlled Stratum error instead of
an indexing/cast failure that terminates the session.
Restart to replace cached jobs. See [validation and compatibility notes](xelis-target-validation.md)
for pinned daemon/miner sources, live tests and the separate v3 modernization limit.

The v1 native wrapper also fixes an 88-byte overrun beyond 112-byte MinerWork:
the native function reads and mutates a 200-byte state. Previously, unrelated
heap contents could affect proof hashes, and hashing could corrupt caller work
before block identity was calculated. Historical v1 acceptance/rejection results
cannot be certified from that validator alone; this release does not reconstruct
or reprice historical shares. The corrected wrapper uses a private, aligned,
zero-padded state and passes pinned upstream known-answer tests.

Solved headers are now returned per share instead of overwriting shared job
state. Difficulty/algorithm changes refresh work even with an unchanged work
prefix. Unsupported algorithms (including v3), missing/inconsistent difficulty
and malformed RPC responses fail before publication and produce redacted Error
diagnostics. Only canonical `xel/v1` and `xel/v2` work is accepted.

A confirmed unsupported algorithm or disagreement between header and miner-work
consensus fields now retires all prior assignments, hides old work from new
authorizations, and rejects obsolete submissions before proof processing or
admission. The transition disconnects active sessions without IP bans so miners
can fail over; new subscribe/authorize attempts disconnect before address RPCs.
Suspended listener admission now closes new TCP sockets before Stratum/TLS setup;
it reopens automatically after supported recovery. Miners without failover may
reconnect repeatedly during suspension; that expected churn alone does not imply
an attack. The first consensus mismatch still suspends immediately, with no
second-response delay. Authorization racing retirement closes quietly without
an assignment Error diagnostic.
Expected local admission refusals now retain their Debug classification even if
recovery reopens admission during cleanup; unrelated setup failures remain Error.
Only explicit local-refusal markers receive that Debug classification. Generic
Stratum setup errors stay visible at Error even while admission is closed;
Bitcoin BLAKE2b's expected isolation refusal uses the explicit marker too.
Retired-job rejections do not affect invalid-share counts or trigger bans,
including after recovery. Supported recovery creates fresh assignments and never reactivates
the retired jobs. Temporary RPC outages retain compatible work; caller-requested
cancellation stays silent. Refresh failures log once per outage, with an Info
recovery diagnostic carrying the consecutive failure count. Suspended refresh
failures also emit a reminder at most once every ten minutes of monotonic elapsed
time, unaffected by wall-clock changes. Shares and block
RPCs admitted before retirement retain their subsequent accounting/acceptance
results.
The pinned real-daemon fixture also verifies acceptance of an originally issued
timestamp after newer timestamp-only work is obtained. Template replacement
semantics are retained; see the [freshness evidence and limits](xelis-target-validation.md#timestamp-only-template-freshness).

Xelis startup now requires an x64 native library exporting v1 and v2 hash
functions plus `blake3_export`, passing the proof-hash and keyed/unkeyed Blake3
known-answer self-tests. Zeroing, unwritten
or incorrect native hash output refuses startup before work can be issued.
Unsupported architectures and the uncertified bundled Windows ABI
fail pool startup instead of allowing miners to receive unusable work. The
original five-argument generic `RpcClient.ExecuteAsync` CLR signature is retained;
bounded calls use the separate `ExecuteBoundedAsync` API.

**Xelis extension compatibility:** custom callers/subclasses must update and
rebuild. `ProcessShare` and `ProcessShareInternal` return a share/template tuple;
`SubmitBlockAsync` takes that serialized template instead of the shared header;
`DifficultyToTarget(double)` is replaced by the exact `BigInteger` API. See the
[extension migration table](xelis-target-validation.md#xelis-extension-api-changes).

<a id="unreleased-after-v030-smtp-notification-tls-migration"></a>

## v0.4.0-rc.1: SMTP notification TLS migration

Before upgrading a pool with administrative email enabled, set
`notifications.email.tlsMode` to `"startTls"` on ports 25/587 or `"implicitTls"` on
port 465. The SMTP relay must present a trusted, valid certificate whose name
matches `notifications.email.host`. Missing STARTTLS and certificate failures stop
delivery; there is no automatic fallback to plaintext. For an unauthenticated
relay on the same host, the explicit `"localPlaintext"` mode accepts only a
numeric loopback address and no SMTP credentials. Update copied example files
before enabling alerts. See the [SMTP transport migration guide](configuration.md#smtp-transport-migration).

<a id="unreleased-administrative-notification-activation"></a>

## v0.4.0-rc.1: administrative notification activation

`notifications.admin.enabled` now consistently controls validation, event
subscriptions and critical delivery. The legacy top-level
`notifications.enabled` field is deprecated and ignored; a `true` legacy value
with disabled admin notifications now logs a startup warning. The `examples/`
configurations omit the legacy field. An active admin
configuration must have at least one usable transport: a nonblank recipient
with SMTP settings, Pushover with user and token, or both. Sender and recipient
email addresses must be plain addresses, and a whitespace-only sender name is
invalid when email is selected. Blank recipients no
longer trigger email attempts; an enabled critical alert with no transport
reports an error. Review conflicting flags and provider fields before
upgrading. Ordinary email and Pushover attempts start independently with a
15-second limit per channel. Pushover messages and titles are bounded to its
1024 and 250 character limits, and HTTP success requires `status: 1` in the
response. The `-rs` importer still ignores live notification settings.
Uncertain-payout Pushover alerts now direct operators to retained evidence and
wallet history even when email is unavailable. Ordinary timeouts identify the
failed channel, while cancellation during host shutdown is treated as expected.
Each channel now processes its own ordered event queue, so stalled email does
not delay later Pushover alerts. Pushover requests share a two-request gate
that keeps one slot available to critical alerts during ordinary traffic.
Payout alert formatting now runs after the scheduler handoff. Ordinary queue
depth is capped at 256 for formatting and each transport; overload logs counted
omissions. Disabled events do not occupy slots, routine alerts leave 32 slots
for incidents, and omitted payout or marked financial/security alerts report
their pool at Error level. Oversized payout events use compact operator summaries
before queueing, retaining per-outcome aggregate counts and amounts. Share
Recorder policy-fallback alerts no longer depend on successful-payment alerts.
Timeouts bound the local wait and do not prove the provider rejected a message;
Pushover `status: 1` confirms queueing by the provider, not human receipt.
See [notification activation and migration](notifications.md).

<a id="unreleased-after-v030-verify-daemon-rpc-tls-certificates"></a>

## v0.4.0-rc.1: verify daemon RPC TLS certificates

HTTPS/HTTP2 and WSS daemon RPC transports now use platform certificate validation
instead of accepting arbitrary server certificates. All coin families using the
shared client, plus the independent Ergo and Alephium HTTP clients, are affected.
Endpoints with expired, untrusted or mismatched
certificates must renew/replace them or provision their independently verified
private CA into the service/container trust store before upgrading. Restart to
retire existing pooled connections. Look for `tls-handshake` in structured RPC
Warning/Error diagnostics if a daemon fails to reconnect. No database migration
or insecure-skip option is added. Daemon JSON-RPC HTTP clients no longer follow
redirects, preventing Ergo/Alephium API-key headers and shared-client POST
bodies from reaching a redirected origin. Configure the final daemon/proxy URL
directly. See
[daemon TLS compatibility and testing](rpc-tls.md).

<a id="unreleased-after-v030-daemon-rest-tls-and-redirects"></a>

## v0.4.0-rc.1: daemon REST TLS and redirects

Beam explorer, Conceal and Warthog node REST calls now honor the selected
endpoint's `ssl` and `http2` settings and refuse redirects. Existing
`ssl: true` or `http2: true` configurations that previously sent REST over
HTTP will now require a trusted HTTPS endpoint. An HTTP-only daemon or a proxy
that cannot negotiate the requested HTTP/2 version will fail without a
plaintext or HTTP/1.1 fallback. **Upgrade the endpoint before restarting the
pool**: place a trusted TLS proxy in front of a native HTTP listener, point
`host` and `port` at its final HTTPS address, and provision certificate trust
for the Miningcore service. HTTP redirects cannot perform this migration.
See the [daemon REST migration guide](rpc-tls.md#beam-conceal-and-warthog-rest-endpoints).
Before restarting production pools, verify certificate trust and name, HTTP/2
ALPN when enabled, REST root paths, and proxy-to-daemon isolation on staging;
check Warthog's separately configured WebSocket listener as well.
If a daemon does not reconnect, look for `RPC diagnostic` Warnings with
`transport: "Rest"` and `failure` of `tls-handshake`, `http2-negotiation` or
`redirect-refused`. The record identifies the pool and daemon index without
logging the host, port or wallet URL.
With `perPoolLogFile` enabled, the warning also appears in that pool's log.

<a id="unreleased-after-v030-warthog-wallet-private-key-secrecy"></a>

## v0.4.0-rc.1: Warthog wallet private key secrecy

Warthog wallet address checks now derive the address locally, removing the
private key from daemon REST URLs and startup errors. Invalid keys and
non-lowercase pool addresses fail before daemon startup checks when payment
processing is enabled for both the cluster and pool. If an older version ran
with Warthog payments enabled, follow the
[Warthog key incident guidance](warthog-wallet-key-security.md).

<a id="unreleased-after-v030-native-floating-point-state-on-cryptonote-load"></a>

## v0.4.0-rc.1: native floating-point state on CryptoNote load

CryptoNote's Linux shared-library link no longer passes `-Ofast` to the linker
driver. GCC 12 and earlier, and affected Clang versions, can otherwise add startup
code that enables FTZ/DAZ on the thread that first loads the library, including a
managed thread making its first CryptoNote P/Invoke. Subnormal inputs or results
can then become zero, affecting later arithmetic on that thread and threads it
spawns. Ordinary configured mining difficulties have not been shown to fail.

This affects earlier Ubuntu 22.04 compatibility archives and source builds with
GCC 11/12, including Ubuntu 22.04 and Debian 12. Standard Ubuntu 24.04/26.04 GCC
builds and the Ubuntu 26.04 release container do not have this startup mechanism:
[GCC 13 changed shared-object fast-math startup behavior](https://gcc.gnu.org/gcc-13/changes.html).
Custom toolchains still require validation. Windows prebuilt libraries are unchanged.

Replace an affected installation with a fixed archive for the same supported host,
or rebuild the native libraries from the fixed source using the documented build
driver, then restart Miningcore to retire threads with inherited state. Do not mix
archives built for different Ubuntu/glibc targets. Object optimization and hashing
code are unchanged; `-s` now lives explicitly in `LDFLAGS`, preserving stripped
CryptoNote artifacts. The Linux load/unload gate checks all 25 shipped libraries
in eight floating-point modes before managed tests. This does not establish that
every subsequent exported hashing call preserves state; see the
[native contract and validation limits](native-cpu-portability.md#floating-point-environment-at-native-library-load).

<a id="unreleased-after-v030-ergo-exact-proof-and-network-difficulty"></a>

## v0.4.0-rc.1: Ergo exact proof and network difficulty

Ergo now derives proof difficulty, candidate credit limits and accepted-share
`NetworkDifficulty` from the full Autolykos integers, removing Bitcoin compact
target rounding. Candidate admission retains the strict `hit < B` rule. The
existing difficulty units, stored-share division by 256, payout normalization
and wire target format are preserved. Invalid targets fail before work issuance.

New Ergo shares can receive slightly different PPLNS/PPLNSBF window scores
because their network difficulty is now exact to double precision. Existing
persisted shares and financial receipts are not repriced. A PostgreSQL settlement
regression verifies exact network metadata, replay, rollback and partial-window
allocation. See [the accounting audit](non-bitcoin-candidate-credit.md#ergo-exact-difficulty-follow-up).

<a id="unreleased-after-v030-settlement-inputs-and-candidate-credit"></a>

## v0.4.0-rc.1: settlement inputs and candidate credit

PROP, PPLNS and PPLNSBF now fail closed on nonpositive or nonfinite stored,
adjusted or network difficulty **across all coin families**. A bad legacy row or
a handler adjustment returning zero stops settlement for that pool, including
later blocks. Invalid-share diagnostics identify the pool, miner, timestamp and
share/settlement heights without exposing IP/agent data. Rows are never silently
ignored, removed or repriced.

Back up shares and financial receipts, and follow the
[pre-upgrade audit scope procedure](bitcoin-minimum-difficulty.md#choose-the-audit-scope)
before enabling affected pooled payouts. The default
[full read-only audit](../scripts/release/audit-settlement-shares.sql) explicitly checks PostgreSQL NaN
and infinities as well as zero/negative values, and flags oversized finite
credits for review, including PPS receipt-only liabilities after statistical
share retention. It reports invalid PPS monetary inputs separately from finite
receipt totals. The oversized sums cover flagged receipts only; the linear
excess estimate is a screening amount, not exact financial reconciliation.
Merged event pairing also flags otherwise nonoversized parent or auxiliary
shares and PPS peers linked to oversized evidence by accounting ID, without
counting a row again for each matching peer. Both directions deserve review;
PPS role identification is not a prerequisite. Review both pools; missing/pruned peers
or mixed payout schemes leave incomplete pairing coverage. Raw oversized comparisons apply only to identity difficulty
adjustments; Alephium, Ergo and Kaspa require the deployed family/symbol scale.
Positivity alone misses NaN. Audit and reconcile historical
liabilities; one inflated retained PROP share can dominate a round. The query
cannot validate custom `AdjustShareDifficulty` overrides or establish the
legitimacy of old positive credits. PPS evidence retention also prunes PPS
`balance_changes`; archive receipts/changes before that horizon. Applied balance
changes alone cannot reconstruct exact per-share calculated liabilities. Run the
multi-scan audit on a current replica or in a quiet maintenance period on large
databases to avoid a long snapshot delaying vacuum. Missing receipt schemas or
unarchived pruned evidence are incomplete coverage, not a clean audit. See the
[settlement audit procedure](bitcoin-minimum-difficulty.md#pre-upgrade-settlement-audit--all-coin-families).
Positively established never-PPS/never-pooled-merged deployments with legacy
schemas can use the separately documented shares-only screening without adding
accounting tables. It does not audit monetary liabilities or clear missing PPS
history; uncertain or financial-accounting history still requires the full path.
Both audit scripts are packaged under `scripts/release/`, not as schema migrations.

Bitcoin/merged/BLAKE2b candidates now receive credit bounded by immutable
qualifying chain targets. Automatic difficulty is bounded by the easiest current
chain target, and falling ceilings lower compatible dynamic assignments on the
next broadcast. Explicit static/device/configured floors stay enforced and warn
when incompatible.

Non-Bitcoin families now cap **every** accepted candidate, including exceptionally
strong proofs, at its issued template's validated immutable threshold in that
validator's difficulty units. Automatic assignments respect current network
ceilings. This hard ceiling deliberately overrides VarDiff `MaxDelta` smoothing
on a network decline. If a configured/device floor exceeds the ceiling, queued
automatic increases are discarded and oversized work drops to the least
excessive legal floor; the floor stays enforced and ordinary VarDiff resumes
when the range becomes compatible. Explicit miner/device/static assignments
remain intact across broadcasts and later automatic updates.
`mining.suggest_difficulty` and `mining.suggest_target` now establish persistent
VarDiff minimums: miners using suggests as a starting hint will no longer see
automatic retargets below their last accepted suggestion. Kaspa password
hints with `EnableStaticDifficulty=false` remain automatic initial seeds and
are capped before first publication. Embedded target protocols, including Zano,
apply pending assignments before capturing work. Bitcoin policy hooks remain
scoped to their existing implementations.

Xelis and Zano now reject `shareMultiplier` values other than 1 at startup:
their previous mixed-unit contracts cannot safely price candidates. Warthog
legacy mainnet uses conservative **unit candidate credit and an automatic unit
assignment ceiling** until its SHA256d and Janus share domains are aligned;
higher explicit/configured floors still warn. Warthog testnet requires Janus
mode, matching its verifier. Invalid candidate targets are rejected during job
initialization, retaining previous valid work; issued policies are cached and
shared by snapshots. Historical credit is not repriced. Audit affected rows
and retained financial evidence using the family-specific scaling documented
in [non-Bitcoin candidate accounting](non-bitcoin-candidate-credit.md).

Handshake, Xelis, Kaspa and its variants, and Alephium compare full proof hashes
directly, avoiding lossy compact-target rounding in candidate detection and proof
difficulty. Alephium also preserves its unsigned 24-bit mantissa target during
job initialization, eliminating false-positive candidates above the exact
target. Equihash/Verus candidate ceilings use the exact selected block target,
including Verus merged-target overrides, independently of displayed parent
difficulty. Unknown policies fail before work issuance. Repeated identical Nexa
and Satoshicash suggestions establish the floor without republishing work. Zano
applies deferred difficulty once per publication so template updates cannot
silently change the issued difficulty after the notification decision.

New `miningcore_difficulty_assignment_total{pool,outcome}` events distinguish
assignment compatibility from Stratum admission. Outcomes are fixed labels:
`assignment-above-network`, `vardiff-floor-above-network`, and
`vardiff-floor-incompatible`. Compatible intervals reset warning deduplication.
Alephium applies the latest published chain's ceiling; differing chain-pair
targets can cause assignment churn (see the deployment notes).

The dependency graph explicitly pins the patched
`System.Security.Cryptography.Pkcs` 10.0.13 transitive dependency. Remove the pin
only when upstream packages resolve that version or later and restore/audit
checks pass. The native export regression probe now searches the test assembly
directory, matching VSTest's native-library deployment layout.

<a id="unreleased-in-flight-difficulty-assignments"></a>

## v0.4.0-rc.1: in-flight difficulty assignments

Static/NiceHash and minimum-difficulty assignments preserve original credit for
retained generic jobs for less than 30 monotonic seconds. Newly issued work has
its own target and job ID; duplicate proofs remain shared across IDs. BLAKE2b
keeps its exact immutable assigned-target contract. Canonical Bitcoin publishes
an outstanding minimum target before its next job. See the
[issued-difficulty policy](difficulty-assignment-grace.md) for expiry, legacy
header/group-only protocol limits, live tests and custom integration changes.
No database or relay migration is required. Reconnect workers during rollout.

Ergo, Ethereum and Kaspa-family duplicate identities follow the actual validated
nonce. Cortex includes the verified 42-edge solution, preserving distinct valid
cycles on the same nonce. Submitted byte fields across Bitcoin/merged mining,
Handshake, Satoshicash, Warthog, Nexa, Xelis, Alephium, Beam, Progpow and
Equihash/Verus now require advertised widths and strict ASCII hex before proof
work and duplicate lookup. Prefixes, odd tails, whitespace and non-hex aliases
are rejected; blob nonces cannot admit a trailing newline. Verus PBaaS duplicates
use the actual daemon nonce and are committed only after successful validation.
Rejected proofs remain retryable and concurrent
aliases have one winner. Ordinary authorization is exempt from the difficulty
request budget; static/NiceHash hints remain bounded. Invalid Bitcoin suggestions
are recoverable and unchanged suggestions do not republish work.
Bitcoin suggestions use invariant floating-point grammar without grouping
separators on every server locale. Kaspa short nonces use the connection prefix
plus a left-padded miner tail; full nonces and equivalent short echoes share one
effective proof identity. Miners must send byte fields at the announced width;
Progpow requires its protocol's `0x` prefix (case-insensitive) before nonce and
header/mix hashes. Malformed prefixes, short/nonstring fields and incorrect
parameter counts return recoverable Stratum errors before proof work.
The generic and Firo/Kiiro/Realichain/Telestai verifiers accept uppercase header
and mix hashes on the first proof as well as recognising duplicate case aliases.
Raw submit JSON is validated before conversion; null, scalar, object, nested and
nonstring parameters return `invalid params` through normal Stratum dispatch.
Exactly five string parameters are required; monitor firmware/proxies appending
a sixth field during commissioning. Existing invalid-share banning still applies.
Omitted optional share-banning settings no longer throw while handling a rejected
share; configured policies retain their existing behavior.
Bitcoin, merged mining, Handshake and Satoshicash derive extranonce2 validation
from each job's actual coinbase placeholder layout. Firmware that ignores the
advertised `extranonce2_size` now receives `incorrect size of extraNonce2`; those
wrong-width coinbases would have been invalid block candidates. Physical
firmware/proxy commissioning should monitor that error, duplicate rates,
low-difficulty rejections, stale shares, connection resets, accepted-difficulty
totals and PPS/PROP/PPLNS accounting. The unused `invariant` argument of the
protected `ReadSuggestedDifficulty` helper has been removed; custom pool
subclasses should use the single-argument call. Wire parsing remains invariant.

The native job counter wraps atomically in its positive range, keeping long-lived
direct SOLO pools usable without restarting at counter exhaustion. Progpow's
pool-local snapshots retain their backing ID. Kaspa-family block submission retains
each accepted candidate's private nonce-bearing block, correcting a pre-existing
concurrent nonce overwrite race; ordinary shares avoid protobuf header cloning.
Physical IceRiver/Bitmain ASIC commissioning remains **pending** in the GPU-only lab.

<a id="unreleased-handshake-difficulty-notification-and-cryptonote-family-targets"></a>

## v0.4.0-rc.1: Handshake difficulty notification and CryptoNote-family targets

Handshake static-difficulty authorization now sends `mining.set_difficulty` under
the worker assignment gate, so miners receive the difficulty the server enforces.
Notification failure closes the connection; reconnect to obtain a fresh assignment.

Conceal, Cryptonote and Zano now copy full-width targets and discard only the signed
integer prefix, with explicit zero padding for shorter values. Low-difficulty ports
previously advertised zero or incompletely padded targets. These three families now
reject assigned difficulty below **1** instead of saturating only the wire target and
underweighting accepted work. Startup checks cover endpoint difficulty and explicit
VarDiff minimum/maximum, direct/queued assignments and job preparation share the same
protocol bounds. Conceal/Cryptonote's four-byte targets now retain at least **101 target
units**, limiting excess miner work per nominally credited share to **less than 1%**.
The maximum whole-number assignment is **42,524,428** (`Math.Floor(Math.BitDecrement(4294967296d / 101d))`).
Nonzero targets alone were insufficient: at difficulty `2.2e9`, rounding to one target
unit made an XMRig miner perform approximately 1.95 times its credited work. The lower
ceiling bounds that truncation while retaining the four-byte protocol and nominal credit.
Ordinary assignments around `1e5`–`1e6` remain supported. Zano's full-width target retains
the largest safe double below `2^63 / 255` (approximately `3.617008641903833e16`).
Encoders also reject zero or insufficient-precision short target output defensively. Dynamic retargeting respects the
appropriate protocol ceiling.

Conceal/Cryptonote now round valid assigned difficulty **down to a whole number** before
storing current/previous/pending work. For example, `1.5` and `1.99` assign and credit
difficulty 1; `2.5` assigns 2. This prevents XMRig's integer conversion from advertising
easier work than the pool's `0.99` validation threshold. Endpoint/static/NiceHash assignments
and VarDiff use the same policy. Effective VarDiff minimums round up and maximums round
down; ranges containing no whole-number assignment fail startup. The rounded starting
endpoint must lie within the resulting integer range. Positive `maxDelta` below 1 is
rejected at startup for these two families; omitted or zero retains the unlimited policy.
Final integer retargets satisfy both the effective range and `MaxDelta` simultaneously.
If their intersection contains no integer, the update preserves retarget metadata and
timing samples without assigning new work. Encoders and
job preparation reject fractional short assignments that bypass normalization. Zano's
full-width assignments keep their fractional values.

Static/NiceHash values remain hints: values below the existing minimum/application
threshold are ignored. A hint that would otherwise apply but lies outside the protocol
range is logged once at Warn and ignored, retaining the current assignment and VarDiff.
Login preparation completes before authorization state or success is committed. Zano v2
sends one authorization response followed by difficulty/job notifications under its gate.
This avoids duplicate success/error responses and preserves previously successful logins
with sub-unit hints. Direct invalid assignments and invalid startup bounds still fail.

**Upgrade action:** raise any sub-unit endpoint/VarDiff bounds on Conceal, Cryptonote
or Zano to at least 1 and remove oversized bounds before restarting. Conceal/Cryptonote
endpoint difficulty and explicit VarDiff bounds above approximately **42.5 million** must
be reduced, including configurations previously allowed below `2^32`. With no explicit
VarDiff maximum, the protocol ceiling applies automatically. Fractional endpoint/hint
values round down; use whole-number settings to express an exact short-target assignment.
Explicit VarDiff bounds must contain at least one integer, and the rounded endpoint must
lie within them. For example, minimum `1.5` and maximum `2.5` require starting difficulty
2; starting `1.5` rounds to 1 and is rejected. Set a positive `maxDelta` to at least 1,
or omit it/set it to zero for unlimited steps. Oversized miner/NiceHash
hints continue to be warned and ignored; they do not disable VarDiff or fail login. Zano's protocol
assignment uses this floor before its existing share-multiplier normalization for
persisted credit. Existing stored shares are unchanged. No database migration is
required. See the [assignment and target validation](vardiff-monotonic.md).

Large proxy/NiceHash connections can exceed the configured target share rate at this
ceiling. Compatible higher-precision targets are tracked in [Issue #213](https://github.com/NINJAK1DD/miningcore/issues/213).

<a id="unreleased-stratum-ban-attribution-and-address-normalization"></a>

## v0.4.0-rc.1: Stratum ban attribution and address normalization

Stratum bans now reject a normalized forwarded client on its validated trusted
PROXY header alone, before request parsing or address admission. Automatic
junk/TLS, login, invalid-share and effort bans no longer target a trusted shared
transport without a distinct validated client identity. Automatic bans also
exclude every trusted proxy address across enabled cluster listeners, including
forwarded claims and direct connections on other pools. Positive ban logs now
require a completed manager invocation; suppression has an Info diagnostic and
a counter with fixed outcome labels. Explicit transport bans inserted by extensions
through `IBanManager` remain effective, including on the next request of an established
forwarded session. The shipped integrated manager has no operator ban API or config;
use the firewall for intentional proxy blocks. Existing ban flags and durations are retained; see
[Stratum ban attribution](stratum-ban-attribution.md) for headerless/`UNKNOWN`,
TLS setup, recovery and deployment requirements.

Dual-stack listeners now normalize `::ffff:a.b.c.d` to `a.b.c.d` throughout
Stratum, including persisted `shares.ipaddress`, `WorkerSessionTracker` keys,
`GetRecentyUsedIpAddressesAsync` results and address logs. Historical database
rows are unchanged; dashboards grouping by textual IP can split historical and
new activity until they normalize both representations. Ban lookups also accept
legacy `::ffff:a.b.c.d` entries from custom ban managers, while new bans use the
plain IPv4 form. The integrated manager now applies its existing `127.0.0.1` and
`::1` ban exemption after normalization, so `::ffff:127.0.0.1` is also exempt.
Request-time rejection logs changed from `Disconnecting banned client @` to
`Disconnecting banned address @`
because the selected address may be the transport. Update external log parsers.

<a id="unreleased-portable-native-builds-and-inherited-overrides"></a>

## v0.4.0-rc.1: portable native builds and inherited overrides

Linux source and release builds now use a fixed CPU baseline, guard optional ISA
dispatch against unavailable OS state, and explicitly select reviewed Makefiles.
Source builds stop with exit code 64 if compiler flags, Make controls or tool
commands are inherited from the environment. This affects packagers using exported
`CFLAGS`, `CXXFLAGS`, `MAKEFLAGS`, `CC`, `CXX` or similar overrides. Unset the variable
named in the error and rerun the documented build driver; the
[complete variable list and build contract](native-cpu-portability.md) explain the
remediation and supported baseline.

> **Runtime requirement:** install a supported, serviced .NET 10 ASP.NET Core runtime from the
> documented Ubuntu package source and keep it updated with normal security maintenance.

TLS-enabled Stratum endpoints rely on the host security policy and accept TLS 1.2 or TLS 1.3 on
supported, patched hosts. Legacy miners limited to TLS 1.0 or TLS 1.1 must be upgraded or replaced.

<a id="unreleased-bitcoin-family-duplicate-subscription-policy"></a>

## v0.4.0-rc.1: Bitcoin-family duplicate subscription policy

Pools served by `BitcoinPool`, including Bitcoin, Litecoin, Dogecoin, Bitcoin Cash
and inherited merged-mining Stratum, now preserve the original extranonce and work
after a duplicate `mining.subscribe`. The first identified duplicate receives error
`20` with `result: false`; another closes the connection without a reply. BLAKE2b
keeps the same wire policy. Best-effort `miningcore_stratum_admission_total` counters
with outcomes `duplicate-subscribe-warning` and `duplicate-subscribe` distinguish
single retries from repeated attempts when telemetry publication succeeds. Terminal
BLAKE2b difficulty-budget disconnects also permanently close the worker job registry.

**Upgrade action:** test firmware/proxies on an isolated endpoint before upgrading.
Subscribe once per upstream connection; reconnect to obtain a new assignment.
Clients that treat the first error as fatal may reconnect, and deliberate repeat
loops will disconnect. A terminal close can discard queued acknowledgements;
already admitted shares retain their accounting ownership. Independent pool
dispatchers are outside this fix. See the [protocol scope, telemetry and proxy
guidance](bitcoin-subscription-policy.md).

<a id="unreleased-bounded-stratum-connection-admission"></a>

## v0.4.0-rc.1: bounded Stratum connection admission

Every internal Stratum pool now limits reconnect startup rate and concurrent dispatches
across all its ports, with bounded client-address retention and monotonic expiry.
Defaults allow a 200-connection pool burst and 100 per second, 4,096 active dispatches,
and a 32-connection burst/two per second/256 active dispatches per client address.
**Upgrade action:** these defaults apply to existing configurations too. Before upgrading,
configure `pools[].connectionAdmission` for pools exceeding **4,096 concurrent miners**,
farms exceeding **256 miners behind one address**, or larger restart bursts. Every pool
logs its effective limits at startup and exports limits and occupancy for advance alerts.
There is no unbounded/disabled mode; choose measured finite limits. Raising pool rate,
burst, concurrent capacity or idle retention also requires sufficient `maxTrackedAddresses`
(`maxConcurrentConnections + burst + connectionsPerSecond * idleExpirySeconds`).
Invalid combinations fail configuration validation rather than silently starving new identities.
The default tracked-address cap is 32,768, providing headroom above the default
16,296-entry sizing requirement. Startup trust lists are parsed once into an immutable
normalized lookup shared by admission and header processing; trust changes require restart.
Advisory and refusal warnings each have their own one-per-minute budget, and attempts
reaching a stopped admission controller are counted separately as `stopped`, without
warning during routine shutdown. Both Prometheus packages are updated to 8.2.1 to
fix concurrent scrape/collector-registration failures during pool startup.
Real HTTP tests cover the production exporter overload on shared and dedicated
listeners, including admission samples, content type and protected response headers.
Host shutdown and financial fail-stop take precedence over simultaneous parser errors
before the first request owns its handler, without masking failures after ownership.
The same rule applies to the outer setup/teardown catch, so shutdown cannot hide an
established connection's teardown failure.

**Reverse proxies:** without a usable trusted PROXY v1 identity, all miners behind a
front-end share its per-address rate and concurrent cap. Configure explicit trusted peers
and mandatory valid headers, or deliberately size the shared-address limits for the whole
fleet. Trusted transports awaiting identity have a separate 256-slot pool-wide
`maxPendingIdentities` cap; size it for handshake latency and protect the front-end too.
Refused transports close immediately without an automatic IP ban or disruption to
existing miners and owned accounting work. Startup requires a complete request within
ten seconds, including TLS/PROXY setup; partial bytes no longer keep startup alive.
Expiry is counted as `startup-timeout`, without an error-level message or IP ban.

Trusted PROXY clients are attributed only after strict v1 validation. Invalid framing,
address-family mismatches, ambiguous IPv4 literals and malformed ports are rejected;
configure CRLF-terminated headers and explicit trusted proxy addresses. LF-only headers
are now rejected, the 107-byte wire limit is checked before decoding (including partial
headers), and `PROXY UNKNOWN` retains the transport peer. Trust matching normalizes
IPv4-mapped IPv6 on both sides, so an IPv4 allowlist entry also matches its mapped peer.
Invalid trust-list entries now fail configuration validation. See
[Stratum connection admission](stratum-connection-admission.md) for operator controls,
NAT/proxy policy, bounded metrics, firmware reconnect recovery and validation evidence.

<a id="unreleased-blake2b-difficulty-request-budget"></a>

## v0.4.0-rc.1: BLAKE2b difficulty request budget

[#152](https://github.com/NINJAK1DD/miningcore/issues/152) limits miner-requested BLAKE2b
difficulty negotiation to an eight-request burst and one replenished request per ten
seconds per connection. Suggest-difficulty, configure minimum-difficulty and authorization
with a parseable `d=` static-difficulty password control share the budget, including
duplicate requests. Excess requests receive a protocol refusal;
eight consecutive refusals close the connection. First subscribe, ordinary authorization
without static difficulty, shares
and server-driven VarDiff remain available while the budget recovers. Successful
changes retain difficulty-before-notify ordering and immutable target/credit binding.
The first duplicate subscribe receives an error while preserving work; another duplicate
closes the connection. Malformed subscribe/configure/authorize requests consume allowance
without state mutation; missing IDs remain uncharged. Subscribe validates parameters before
external lookup or extranonce mutation, and a valid initial subscription stays free even
after malformed requests exhaust the allowance. Numeric-string minimum difficulty remains
compatible and is parsed once. Miner-selected values that cannot produce a BLAKE2b target are rejected before
acknowledgment or state mutation while still consuming admission allowance.
BLAKE2b suggestion strings now use the same invariant decimal/exponent notation as
minimum-difficulty configure, independent of server locale. Decimal commas and grouping
separators are not accepted; malformed suggestions keep their acknowledgement/no-op
compatibility behavior and consume allowance. Canonical Bitcoin parsing is unchanged.
Authorization preserves scalar worker/password conversion,
and authorize/configure tolerate ignored trailing fields. Canonical Bitcoin now declines
minimum-difficulty negotiation with a missing value without dropping the connection.
Terminal events have structured Info diagnostics and bounded admission counters; custom
BLAKE2b templates must disable version rolling. Cross-connection churn defenses are
tracked separately in [#180](https://github.com/NINJAK1DD/miningcore/issues/180).
See the [policy and validation evidence](bitcoin-blake2b.md#miner-requested-difficulty-budget).

<a id="unreleased-bitcoin-family-response-publication-failures"></a>

## v0.4.0-rc.1: Bitcoin-family response publication failures

[#183](https://github.com/NINJAK1DD/miningcore/issues/183) closes a Bitcoin-family
connection when work publication fails after its response has started. It does
not send a second response, including when the first attempt failed to enqueue.
Buffered requests cannot restart the session. Valid accepted shares retain their
accounting and do not acquire invalid-share or ban penalties from later publication
failures. Successful canonical Bitcoin/direct-SOLO ordering and immutable credit
binding are preserved. See the [handler audit and reconnect policy](bitcoin-response-publication.md).

Managers now witness proof acceptance before merged statistical accounting or
candidate work can throw. Admitted shares keep their valid-share and block-time
bookkeeping even when acknowledgement fails. Terminal job insertion is permanently
closed, including broadcasts already constructing work. Cleanup preserves the
original error and its report flag is independent of earlier disconnects.
Ordinary invalid-share bans and recovery-response shutdown cancellation do not
consume that report flag. A faulty accepted-share telemetry or logging observer
cannot prevent acknowledgement. Accounting or work-publication failures after proof
acceptance still close the session without a rejection response: operators may see
miner resets with only a bounded diagnostic category, and should investigate the
accounting/publication path rather than treat those resets as invalid proofs.

Shared transport hardening applies to **all pool families**: balanced pipe reads,
buffered-line disconnect checks, synchronous queue admission, and explicit
teardown cancellation for peer EOF/host stop. Unexpected queue closure still fails;
normal teardown does not create a new connection/publication error. Independent
handler failures remain visible. Family-specific policies outside Bitcoin are
tracked in [#192](https://github.com/NINJAK1DD/miningcore/issues/192).

An invalid share that triggers a ban closes the session without attempting its
JSON-RPC rejection response; non-banning rejections retain their normal response.
Downstream pool overrides must add and forward the new `CancellationToken` argument
to `OnRequestErrorAsync`. The new `CloseRequestPublicationFailure` hook owns terminal
cleanup, and `ClearJobs()` remains non-terminal. See the
[pool extension migration notes](bitcoin-response-publication.md#downstream-pool-extension-compatibility).

Test maintenance accompanying #183 also corrects a calendar-sensitive paired-share
recovery fixture: both shares now use one captured current UTC timestamp so valid
evidence stays within the real-clock replay horizon. Production replay protection
and transactional assertions are unchanged; see the
[repair and validation evidence](integration-deadline-tests.md#october-recovery-fixture-repair-and-validation).

<a id="unreleased-blake2b-assignment-ordering"></a>

## v0.4.0-rc.1: BLAKE2b assignment ordering

[#182](https://github.com/NINJAK1DD/miningcore/issues/182) serializes worker difficulty
changes, server broadcasts and immediate VarDiff updates per connection. Difficulty
mutation, `mining.set_difficulty`, immutable target/job creation and `mining.notify` now
complete together, so a concurrent producer cannot snapshot a target that differs from
the latest announced difficulty. Previously issued work retains its original target and
credit basis. Address-validation RPC and share submission/accounting run outside the gate.
Subscribe resolves NiceHash autodiff before acquiring the gate and committing subscription
state; an authorize-before-subscribe client cannot hold up broadcasts during the API lookup.
The parsed user agent and lookup result are carried together into the subscription commit.
Each successful acquisition releases its exact semaphore, including protocol-error paths.
The same gate covers the enabled-state check and calculation for both share and idle
VarDiff updates. Fixed-difficulty configure/static authorization cannot disable VarDiff
between a calculation and its publication or be overwritten by a stale retarget.
If work publication fails after subscribe, configure, suggest, static authorization or a share submission has
already been acknowledged, the connection closes without a second response for the request.
Buffered requests cannot reopen it. Errors before acknowledgement remain recoverable;
successful responses retain difficulty-before-notify ordering. Omitted/null subscription
parameters work on canonical Bitcoin and BLAKE2b, and authorization preserves date-shaped
scalar conversion under non-English cultures.
Unexpected unrepresentable post-acknowledgment assignments use the same terminal latch
and invalidate jobs. The `publication-failure` admission-counter outcome counts each
terminal publication failure once. Accepted shares remain credited and do not acquire
an invalid-share count or ban penalty when subsequent VarDiff publication fails.
Canonical Bitcoin's post-response policy is documented in the
[Bitcoin-family publication policy](bitcoin-response-publication.md).
BLAKE2b continues to reject canonical direct-coinbase SOLO options at startup.

Omitted BLAKE2b VarDiff maxima now use the highest representable difficulty as an effective
runtime ceiling, without modifying configuration. The shared timing and arithmetic changes
are described separately below.

<a id="unreleased-shared-vardiff-timing-and-arithmetic"></a>

## v0.4.0-rc.1: shared VarDiff timing and arithmetic

**Upgrade action required:** every configured `varDiff` block, across all pool families,
must specify a finite `minDiff` greater than zero. Omitting `minDiff` deserializes to zero
and now fails startup validation, so a previously running configuration may fail to restart
after upgrading. Before restarting, set an explicit positive `minDiff` appropriate for the
coin and endpoint in every `varDiff` block. A configured `maxDiff` must also be finite,
positive and at least `minDiff`; omitting `maxDiff` remains supported. `targetTime` and
`retargetTime` must be finite and positive. A specified `maxDelta` must be finite and
nonnegative; zero or omission still disables delta limiting. Previously accepted infinity
or negative delta limits now fail startup and must be corrected before restarting.

[#184](https://github.com/NINJAK1DD/miningcore/issues/184) corrects shared VarDiff behavior
across pool families. Share and idle producers sample time under the same state lock.
Backward time or invalid interval history rebases the timing window without retargeting
or changing the last actual assignment marker; valid later samples resume adaptation.

No-op idle sweeps preserve the real-share timing baseline instead of creating an artificial
zero interval for a share in the same millisecond. Genuine zero-length windows use a conservative
mean of `0.001 / min(interval count, 10)` seconds, counting the current interval, for proportional
retargeting instead of automatically jumping to a difficulty ceiling. Based on the actual
Unix-millisecond timestamp resolution, full windows use
0.0001 seconds; sparse windows use a larger estimate. Configured `maxDelta`
and difficulty bounds still apply. This avoids parking fast miners at an extreme target
solely because millisecond-quantized timestamps could not resolve their intervals. Normal positive
interval calculations are preserved. Zero windows hold difficulty for target intervals
at or below the estimate, subject to configured bounds. Extreme ratios avoid intermediate overflow/underflow,
delta limits avoid cancellation, and invalid/non-finite inputs produce no retarget.
BLAKE2b supplies its representable runtime ceiling; other families retain their maximum
policy. Shared startup validation now rejects non-finite or non-positive `minDiff` and
configured `maxDiff` values; omitted maxima remain supported. No operator configuration
is rewritten.

[#185](https://github.com/NINJAK1DD/miningcore/issues/185) now moves elapsed share intervals,
context creation and retarget cooldowns to each context's monotonic `TimeProvider` across
all pool families. Forward/backward UTC corrections cannot alter identical monotonic
sample sequences. `LastUpdate` retains its UTC assignment meaning. Positive submillisecond
samples remain measurable; zero and tiny positive means use #184's sample-count-aware
estimate as a burst-rate floor. Ordinary positive arithmetic above the floor is retained.
Idle updates require both full inactivity and retarget intervals; the old one-second
inactivity allowance is removed. Canceled or replaced contexts are checked under the
timing lock. Every family now shares a worker assignment gate across calculation,
publication, fixed/NiceHash changes and pending-difficulty broadcasts. Explicit assignments
clear deferred difficulty. Expected shutdown cancellation is not logged as a sweep error.
Representability bounds and immutable accepted-proof credit remain intact.
No additional configuration or database migration is required. See the
[consumer audit, migration and validation](vardiff-monotonic.md).

BLAKE2b now makes VarDiff publication failures terminal inside the assignment gate for
both idle and share updates. Missing work, a full send queue or another exception cannot
leave a live partially committed assignment: admission closes, jobs clear and the connection
disconnects. Already accepted shares retain their valid accounting. Cancellation before the
operation leaves the assignment untouched; cancellation during the operation closes it
without publication-failure telemetry when the host token is canceled.
The single `AssignmentPublicationFailure` record includes a bounded `failure` category
and optional `code` across idle, accepted-share and request paths. Operators can distinguish
unavailable work from I/O failures without raw exception text or new metric labels.
Subscribe, configure, suggest and static authorization also invalidate failed assignments
under the gate for I/O, unexpected exceptions and cancellation. BLAKE2b suggestions
propagate notification failures, so a queue that recovers after rejecting the difficulty
cannot receive an unmatched job. Failed response enqueues are covered even when configure
already changed difficulty; recoverable pre-response protocol errors remain supported.

<a id="unreleased-bitcoin-family-verified-job-gate"></a>

## v0.4.0-rc.1: Bitcoin-family verified job gate

[#141](https://github.com/NINJAK1DD/miningcore/issues/141) prevents a forced
rebroadcast from publishing a null job while the first Litecoin–Dogecoin merged
template is still unavailable. Parent RPC failures, missing initial auxiliary
templates and caught refresh exceptions now preserve the force signal only after
a verified job exists. Stratum listeners remain inactive through initial failure
and start after recovery publishes the first usable combined job. Existing jobs
still rebroadcast during transient parent failures, and cached Dogecoin fallback
retains its existing degraded-state reporting.

The shared Bitcoin-family job pipeline now enforces the same verified-job gate as
defence in depth for Bitcoin, Equihash, Handshake, Nexa, ProgPoW and Satoshicash
pools. A fixed warning reports the waiting state once per pool start, and shutdown
cancellation cannot race a final forced publication.

Error-free RPC envelopes with no template payload are now handled as unavailable
at warning level across these managers instead of reaching job construction and
producing an error-level exception.

<a id="unreleased-independent-bitcoin-family-job-notifications"></a>

## v0.4.0-rc.1: independent Bitcoin-family job notifications

Bitcoin-family `mining.notify` messages now retain the `clean_jobs` flag supplied
for each notification, even when another call occurs before queued work is
serialized. Returned outer and Merkle-branch arrays are independent, so caller
mutation cannot corrupt another notification or the cached job. Field order,
wire values, coinbase construction and cached immutable strings are preserved.
This covers custodial Bitcoin-family, direct Bitcoin SOLO, merged-mining and
Satoshicash jobs that use `BitcoinJob.GetJobParams`. See the
[caller audit and regression contract](bitcoin-job-notifications.md) for issue #153.

The review follow-up extends snapshot ownership to Equihash/Veruscoin, Xelis,
Warthog, Ergo and ProgPoW. ProgPoW now uses virtual dispatch for its typed
notification and captures each broadcast's flag before miner fan-out. Existing
wire layouts, including Veruscoin's trailing solution, are preserved. The generic
Bitcoin copier handles string arrays by type, and deterministic parallel and real
send-queue regressions cover the ownership boundary.

Difficulty-only updates in all affected pools explicitly preserve existing work
without reading a previous broadcast. Ergo fills each worker's target directly
in its owned snapshot, eliminating the redundant array copy before queueing.

**ProgPoW subscription behavior changes:** initial `mining.notify` now always sends
`clean_jobs=true`. Previously it reused the last broadcast's flag, including
`false`, and could throw before the first broadcast. The seven-field layout is
unchanged. Subsequent difficulty-only updates still send `clean_jobs=false`;
their simplification preserves the previous wire behavior.

**Custom-subclass source compatibility:** the protected `currentJobParams` fields
in BitcoinPool, EquihashPool, ErgoPool, KaspaPool and SatoshicashPool were removed.
Custom subclasses that accessed those fields must use the `OnNewJobAsync` argument
for the relevant broadcast. BitcoinBlake2bPool's obsolete assignment was removed;
MergedMiningBitcoinPool did not use the field. Both compile in CI, but neither has
a dedicated regression test for this field removal.

<a id="unreleased-bounded-postgresql-command-timeout"></a>

## v0.4.0-rc.1: bounded PostgreSQL command timeout

[#147](https://github.com/NINJAK1DD/miningcore/issues/147) defines
`persistence.postgres.commandTimeout` as an integer from **1 to 86,400 seconds**.
Omitted/null retains the **300-second** default. Explicit **zero**, formerly
unlimited in Npgsql, now fails startup with a named diagnostic; it is never
silently replaced. Negative, oversized and malformed values also fail normal and
`-rs` recovery startup, with matching schema bounds.

Before upgrading, replace zero with a reviewed finite duration or omit the field
to use 300 seconds. Positive settings through 86,400 are unchanged; larger values
must be reduced. The main and TLS examples retain their explicit **60-second**
limit. Check your configuration with the **new release's binary** before
replacing the running service:

```sh
dotnet Miningcore.dll -c /etc/miningcore/config.json --dumpconfig
```

A nonzero exit status means the check failed. This command parses, schema-validates
and binds configuration, including the raw timeout policy. Normal startup performs
additional deployment, FluentValidation and cross-field checks and may still fail.
The command starts no mining, database or wallet services and does not verify live
connectivity. Its safe diagnostic output is not a reusable configuration export.
Correct legacy zero values before an incident, because they also block emergency
`-rs` startup.
Read-stage PostgreSQL syntax failures, including invalid TLS combinations as well
as timeout values, now report `invalid-configuration` instead of `internal` in
`--dumpconfig`; the fixed diagnostic continues to omit supplied values and paths.
Connection and cancellation timeouts retain their driver defaults. Review
[the policy, maintenance guidance and live financial rollback/recovery checks](postgres-command-timeout.md)
before changing a timeout. It is not a deadline for an entire transaction, and a
timeout does not establish the outcome of an in-flight COMMIT or wallet payment.

<a id="unreleased-credential-safe-stratum-diagnostics"></a>

## v0.4.0-rc.1: credential-safe Stratum diagnostics

[#157](https://github.com/NINJAK1DD/miningcore/issues/157) closes the unbounded
Stratum request-method telemetry-label path: distinct miner-supplied method names
could create continually growing Prometheus series, consuming memory and inflating
metrics scrapes. A fixed method vocabulary now bounds that cardinality, with unknown
methods grouped as `other`. This does not replace request-rate or resource limits.

The same change removes raw miner JSON,
response payloads, request IDs, PROXY headers and exception text from the audited
Stratum transport/error logs. Diagnostics retain fixed event/rejection categories,
numeric error codes, byte counts and server-assigned connection correlation.
Listener/certificate failures also identify the configured port, and certificate
errors distinguish missing/inaccessible files from invalid certificates or passwords
without exposing filesystem paths or exception text. TLS/cryptographic categories
are shared with RPC consumers. Banned-client messages honor the existing IP-censor flag.
Stratum JSON omits unavailable optional fields instead of emitting null padding;
consumers must accept absent properties. RPC/payment alert filters that previously
matched `failure=other` must account for the shared `tls-handshake` and `cryptographic`
categories; their record shape and payment behavior are unchanged.
Authorization, stale-job and block-acceptance diagnostics no longer echo miner
identity/user-agent text. Unknown request-method telemetry labels become `other`;
known protocol methods retain their labels.

Wire replies, authorization/share decisions, counters, bans and connection lifecycle
are unchanged. Update monitoring that relied on raw messages, and review retained
Debug logs or error fragments for historical credential exposure. This is not global
redaction of databases, statistics, APIs, notifications or third-party logs. See the
[complete inventory, retained metadata and verification contract](stratum-diagnostics.md).

<a id="unreleased-credential-safe-configuration-dumps"></a>

## v0.4.0-rc.1: credential-safe configuration dumps

[PR #159](https://github.com/NINJAK1DD/miningcore/pull/159) restores useful `-dc`/`--dumpconfig`
output and hardens it with an exact-type/member allowlist. The command reads `-c <configfile>`
without starting services, resolving environment credentials or loading coin-template files.
There is no database, daemon, payout or runtime serialization change.

The candidate's diagnostic format is **version 2** (superseding PR #159's initial, unreleased
version 1). Reviewed numeric settings and Boolean switches remain visible. Bounded enum names
such as `PPLNS` and `Integrated` replace the old serializer's numeric enum values. Reviewed
strings become null/`[blank]`/`[set]`, logging level uses a closed vocabulary, API and Stratum addresses become
categories, and reviewed string arrays become counts. Actual credentials, paths, addresses,
extension names/payloads and arbitrary strings never appear. `[blank]` distinguishes empty or
whitespace-only input from nonblank `[set]`; markers do not assert runtime effectiveness. For
example, PostgreSQL ignores empty client certificate paths, rejects whitespace-only paths,
and can consume whitespace passwords. They
do not prove a value is usable, a file exists, or credentials work. Listener categories likewise
distinguish absent/blank input without claiming what startup will bind. Closed-output failures
report `output-unavailable`, not an unreadable configuration file.
See [safe configuration dumps](configuration.md#safe-configuration-dumps) for the full policy.

### Historical behavior and exposure boundary

The boundary is source-based, not an assumed vulnerability affecting every fork release:

- At upstream [e17b7cf3 (2018-10-07)](https://github.com/NINJAK1DD/miningcore/commit/e17b7cf376efc55fde58361aa4d033d3c49bef6e),
  the CLI read the configuration before serializing it in full. Dumps from this implementation
  could contain configured credentials.
- Upstream [350d05fc (2022-01-02)](https://github.com/NINJAK1DD/miningcore/commit/350d05fc973c0a3f8912b3be062d4235821c9384)
  moved dump dispatch before configuration loading. The ordinary fresh-process CLI then printed
  `null`, not configuration credentials. The reviewed fork lineage through v0.3.0 inherited this
  broken ordering. This PR is a functionality fix plus hardening, not evidence that those fork
  releases leaked configuration-file credentials through ordinary `-dc` invocation.
- PR #159 loads the file and emits the safe diagnostic envelope. Custom patches, embedded callers
  and separately invoked full-object serializers must be assessed by their actual behavior; a
  calendar date or version label alone cannot establish their safety.

Operators who retained **full configuration dumps** from the older upstream implementation or
custom builds should restrict access to logs, journals and support attachments. If credentials
were exposed to unauthorized recipients, remove/restrict retained copies where possible and rotate
the affected credentials through normal operational procedures. A retained literal `null` does
not justify credential rotation by itself. No live exposure incident is claimed here.

The new output is a lossy summary, not a backup/export or an extension-field spelling checker.
Tools consuming the previously broken command should explicitly check `diagnosticFormatVersion`.
No unsafe export option is provided. Topology, presence, counts and feature switches remain
sensitive operational metadata; normal startup logs and other commands are outside this boundary.

<a id="unreleased-credential-safe-rpc-consumer-diagnostics"></a>

## v0.4.0-rc.1: credential-safe RPC consumer diagnostics

Audited job managers, payout handlers and shared recovery/notification consumers
no longer render daemon error messages or parsing exceptions directly. Bounded
`RPC consumer diagnostic` records identify operations, failure categories and
numeric daemon codes where available. Update monitoring filters for this prefix.
Shared payout errors retain pool identity, and share rejections retain bounded
reason codes and server-assigned connection identity. Audited local startup errors
and critical recovery/ownership instructions remain actionable without remote text.
Beam explorer diagnostics omit URLs and socket diagnostics omit request/response
payloads; CryptoNote transfer logs omit secret keys.
Xelis template diagnostics omit raw `miner_work`. Non-hex work and work that is not
exactly 112 bytes are rejected before job or chain-height publication, matching the
[XELIS MinerWork contract](https://docs.xelis.io/developers-api/stratum).
Valid work and its optional `0x` prefix remain supported.
Alephium share errors retain their own numeric codes and fixed rejection categories.

Payment alerts withhold free-form error/reconciliation detail and malformed
transaction identifiers while preserving outcomes, amounts and reconciliation
groups. Original RPC results and private evidence remain unchanged. Alerts
distinguish conclusive failures from uncertain outcomes: only uncertain
payments require reconciliation before retrying or releasing ownership. Safe typed
failure metadata can identify a missing wallet-unlock configuration without echoing
the original error. Host-facing daemon startup and pool-run failures also use safe
diagnostics. No database
migration, wallet decision, TLS policy or timeout change is introduced.

See the [consumer audit and operator guide](rpc-consumer-diagnostics.md) for
covered families, historical exposure guidance and explicit scope limits. This
complements transport hardening; it is not a global log/configuration redactor.

<a id="unreleased-credential-safe-rpc-transport-diagnostics"></a>

## v0.4.0-rc.1: credential-safe RPC transport diagnostics

**Monitoring change:** Prometheus/Grafana dashboards using joined RPC batch-method labels
must switch to `batch`; custom/unrecognized single-method labels now become `other`.

HTTP single/batch Trace logs and WebSocket Debug logs now use a bounded `RPC diagnostic`
JSON record instead of requests, responses, subscription payloads or endpoint URLs.
WebSocket/ZMQ reconnect failures report a fixed failure category, never exception messages
or objects. All four ZMQ and three WebSocket job-manager startup announcements report daemon
indices, not URLs, topics or host/port details. Both transports use the same `endpointIndex`:
the one-based position in the full `pools[].daemons` array, including entries without push
notifications. ZMQ indices are resolved before subscription and survive RefCount resubscription,
independently of filtered-map enumeration order. Thread names use the same index. An unknown
endpoint is represented by JSON null (or `unknown` in announcements/thread names), never a
guessed first endpoint or a startup failure.
Built-in RPC command constants populate a finite allowlist, including Bitcoin/AuxPoW, Xelis,
Cryptonote, Zano and the built-in Ethereum/Cortex prefixes; custom methods/prefixes become
`other`. A missing method (batch/ZMQ) is JSON null. Batch telemetry now uses `batch`, and
single-request telemetry uses the same safe method labels. Update monitoring filters that
depended on the old free-form messages or joined batch method names.

The fields are transport, stage, allowlisted method, batch count, HTTP status, WebSocket byte
count, HTTP decoded UTF-16 character count (`httpResponseChars`), elapsed milliseconds,
`endpointIndex`, failure category and numeric failure code. Character counts require no extra
response scan. Null fields mean not applicable or unknown;
HTTP status is not a claim that the daemon operation succeeded. Logging performs no payload
redaction or serialization: request authentication, wire bodies, response/error data, timeouts
and payout decisions remain unchanged. There is no database migration or TLS-policy change.
Failures distinguish timeouts with a structural `TimeoutException` cause from cancellations.
Numeric codes identify .NET `WebSocketError` / `HttpRequestError`, native socket errors or ZMQ
errno, according to the failure category. WebSocket handshake failures retain HTTP status (for
example 401/403) without logging response headers. A null WebSocket `httpStatus` means no
HTTP status was captured, not that the connection or TLS succeeded. Unknown exception types
remain `other`; arbitrary type names and exception text are not a safe diagnostic vocabulary.
Subscription cancellation and source disposal now have coordinated ownership: cleanup runs even
when already cancelled, and disposal waits for worker exit and in-progress cancellation calls.
Async WebSocket cleanup awaits cancellation-registration removal instead of blocking a worker
thread. Throwing callbacks on RPC subscription tokens cannot interrupt unsubscribe or propagate
into parent shutdown; all callbacks on that token still run. A fixed `CancellationCallbackFailure`
diagnostic reports the problem without exception text. Reporting is best-effort if the logging
target itself fails.
Cancellation/disposal exceptions unrelated to subscription shutdown follow the normal
retry path. Terminal worker faults produce a safe Error-level diagnostic without sending
`OnError` into subscribers: polling merged with push notifications must continue when the push
worker stops. This preserves the fallback, not automatic recovery of a terminal push worker;
operators should investigate the diagnostic. Catalogue construction failures degrade method labels
to `other` rather than breaking RPC error handling. Native ZMQ regression tests require the native
runtime staged by the build; they have been exercised on Windows locally and in Linux CI, not
validated on macOS.

**Historical exposure:** releases through v0.3.0 and builds before this fix can record wallet
passwords and sensitive RPC results at Trace, and subscription secrets/URIs at Debug.
Restrict access to retained logs, support bundles, backups and telemetry exports. If exposure
is suspected, rotate affected RPC credentials, subscription tokens and wallet passphrases
using the daemon's procedure. A disclosed private key cannot be made safe by changing a
password; arrange a secure wallet replacement and transfer through the wallet's supported
procedure. Do not paste old payload traces into public issues. Disabling logging does not
remove copies already collected.

This is an **RpcClient-owned diagnostic boundary**, not a global log sanitizer. Returned
daemon error messages, error data and exception causes stay available to callers for
compatibility. Coin-specific caller logs and parsing errors are covered by the
[separate consumer boundary](rpc-consumer-diagnostics.md); original error objects
and private reconciliation evidence remain sensitive.
Configuration dumps remain covered by
[#144](https://github.com/NINJAK1DD/miningcore/issues/144). TLS certificate validation is not
established by safe logging. The design follows the
[OWASP logging guidance](https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html)
by excluding payloads and endpoint data entirely rather than enumerating secret-bearing RPC
methods. Method labels are separately allowlisted from source-controlled protocol constants.

<a id="unreleased-bitcoin-blake2b-header-v2"></a>

## v0.4.0-rc.1: Bitcoin BLAKE2b header-v2

The current compatibility update removes the BLAKE2b startup dependency on the removed
`getdifficulty` RPC and keeps expected BLAKE2b hash work separate from accounting units. Startup/runtime
and payout checks enforce the reviewed long-maturity deployment and GBT transition
contract. Wallet-aware progress and active-chain verification keep immature or
unverified rewards pending without rescaling shares or reversing PPS liabilities.
The current node is exactly **Knots 29.4.3.knots20260508**. Rolling rewards use their
creation-parent MTP and require 25921 wallet confirmations; historical/post-cutoff
thresholds remain 6481/101. Expiry does not release already covered rewards.
See the [29.4.3 review, upgrade and DATUM handoff](bitcoin-blake2b-knots-29.4.3-review.md).
Upgrade both the daemon and Miningcore **before mainnet height 979919**. Old 29.4.2
validation may diverge from 980019 and mining policy can produce incompatible spends from 986399;
keep admission stopped if revalidation/synchronization and reconciliation are incomplete.
The dedicated payout handler verifies retained block headers on pruned nodes, preserves
immature wallet credit, alerts on prolonged contradictory evidence and quarantines
unsupported direct-settlement rows without blocking valid custodial reconciliation.
Custodial orphans are revisited in bounded rotating batches; matching active wallet/header
evidence can restore them under an immutable row-lock check without re-crediting already
confirmed rows.
PROP/PPLNS confirmation is held when a later (or ambiguously same-time) custodial
reward is already Confirmed, including reopened Pending rows after restart. Earlier
development builds could orphan active rewards on wallet -5 errors; subsequent
allocations may have deleted their shares or swept recovered funds. Preserve and
audit original allocation/payment history and spendable backing before recovery;
do not force-confirm held rewards. Such holds now persist as Quarantined under the
row lock, retain stored reward/effort and advance verified progress without crediting.
One warning/alert follows the committed transition; subsequent scans and restarts skip
the row. The [audited closure procedure](bitcoin-blake2b.md#closing-an-audited-allocation-quarantine)
links existing case receipts with a metadata-only, dry-run-by-default psql script.
Stored orphans with unavailable headers remain
quiet during opportunistic scans, and unchanged orphan rows are not rewritten.
Production RPC failures distinguish malformed/truncated JSON framing (701) from
valid JSON with wrong contract shapes or missing required methods (703).
Incomplete RPC errors (missing/non-integer/out-of-range code or non-string message)
and success replies without a result member now fail as structural contract errors;
explicit null results remain supported. The shared HTTP client for every coin also
rejects trailing non-whitespace content after the complete JSON response. Proxies
must return exactly one JSON value; whitespace and final newlines remain supported.
The audit tool is packaged in `scripts/ops/`, outside schema migrations, with release,
installed and source paths documented. Distributed PROP/PPLNS accounting requires
synchronized host clocks; the Created-based recovery guard conservatively holds
ambiguous history even when chain-height order differs.
Single and batch responses use one decoder and reuse parsed result tokens, avoiding
duplicate large template trees. Empty HTTP authentication failures retain transport
classification for merged mining; its diagnostics expose fixed categories and numeric
codes instead of daemon or exception text.
Fixed payout-attestation reason codes distinguish outages, synchronization,
contract drift and process-binding changes. Before upgrading, pause broadcasts and drain
confirmed payout outcomes within the deadline: previously spendable 101–6480-confirmation
coinbases and their unconfirmed spends/change can become unavailable. Reconcile dedicated
wallet `getbalances`, existing payout outcomes and already-credited liabilities before resuming.

The separate `bitcoin-blake2b` template and runtime target the reviewed Bitcoin Knots
29.4.2.knots20260508 hard-fork chain. They do not replace SHA-256d `bitcoin`, enable BTC
direct-coinbase settlement on another chain, or implement the DATUM pool protocol.
The [operator guide](bitcoin-blake2b.md) describes the pinned consensus and miner contract,
isolated wallet/node setup, accounting, startup refusal conditions and validation limitations.
Existing schema migrations remain applicable; no new schema is introduced by this feature.
Do not use the v0.3.0 binaries with this new example: support requires a build containing this change.
**Failure isolation:** multi-pool configurations remain supported. A terminal BLAKE2b pool
failure (including a changed reviewed daemon version or missing mandatory GBT rule) closes
only that pool's listeners and new work/payment admission. Healthy sibling pools continue.
Already-owned submissions and payments finish without pool-local cancellation so accepted
blocks and liabilities can still be persisted. Daemon classifications completing after isolation
are discarded before any block/reward/balance commit; database transitions admitted before
isolation may finish, but do not authorize a new wallet payout. The pool API exposes its
`miningState`, including `draining` and `stopping`, plus a `miningFaulted` flag that preserves
the local fault signal during shutdown. Drain warnings count outstanding admission leases
(including nested leases), starting after 30 seconds rather than during fast drains. The
first three secondary failures remain visible at Info; later failures use Debug without
repeating the primary notification.
A faulted pool requires an operator restart, not an automatic compatibility bypass. Transport
outages instead withhold fresh work and retry. Shared financial-durability and cluster-wide
startup failures retain their existing process-wide shutdown safeguards. See the
[isolation boundary](bitcoin-blake2b.md#multi-pool-failure-isolation) before deployment.
The reviewed activation parameters now share one code contract, checked against the JSON
catalogue and again at runtime. Unexpected nonempty `coinbaseaux.flags` are rejected explicitly
before coinbase construction. Header byte order and the supported miner profile are unchanged.

Full-process GPU validation also exposed shared startup issues fixed independently in
PRs #142 and #143. Their current behavior and compatibility boundaries are documented under
[optional notification startup](#v040-rc1-optional-notification-startup) and
[PostgreSQL credential-safe diagnostics](#v040-rc1-postgresql-credential-safe-diagnostics).

<a id="unreleased-bitcoin-family-initial-work-refresh"></a>

## v0.4.0-rc.1: Bitcoin-family initial work refresh

The shared Bitcoin-family refresh loop no longer forces a null-job rebroadcast before
its first valid job when a template RPC fails. Existing verified work can still be rebroadcast;
generic-Bitcoin and BLAKE2b lifecycle regressions cover error-return and exception paths.
This also affects canonical SHA-256d Bitcoin, not only the new BLAKE2b family.
The original refresh-loop fix did not address notification-array ownership.
That separate [#153](https://github.com/NINJAK1DD/miningcore/issues/153) follow-up is
also included in this candidate; see [independent job notifications](#v040-rc1-independent-bitcoin-family-job-notifications).

<a id="unreleased-optional-notification-startup"></a>

## v0.4.0-rc.1: optional notification startup

Omitting the optional `notifications` section no longer causes a constructor null reference
in the email/Pushover service graph. Omitted or empty sections and disabled admin notifications
remain optional.
Enabled admin notifications without `notifications.email` now raise an explicit
`PoolStartupException` before hosted-service subscriptions or readiness, even when the recipient
is missing or whitespace. Construction remains safe for dependency-injection resolution.

**Compatibility:** normal, non-recovery startup already rejects this incomplete email configuration
in `Program.ValidateConfig`. Custom hosts that bypass that pass now fail when the notification
service starts instead of at later delivery. Recovery mode skips these configuration checks and
does not start this hosted service; its lazy critical sender remains constructible. The critical
sender is a separate, unhosted singleton in normal operation too. An attempted email without a
provider produces an `InvalidOperationException` naming the missing delivery configuration within
the existing critical-delivery aggregate, not a startup exception. Failure handlers catch and log
that aggregate. Other configured critical transports can still be attempted. Configure the email
sender or disable admin notifications; do not rely on
undeliverable critical alerts. No coin-family, accounting or schema change is made.

That original optional-section fix retained the then-existing switch semantics.
The separate [issue #148](https://github.com/NINJAK1DD/miningcore/issues/148) follow-up
is also included in this candidate: [administrative notification activation](#v040-rc1-administrative-notification-activation)
defines the current authoritative `admin.enabled` policy.

<a id="unreleased-postgresql-certificate-validation-issue-146"></a>

## v0.4.0-rc.1: PostgreSQL certificate validation (issue #146)

PostgreSQL configuration now supports explicit `sslMode` values, including
`VerifyCA` and recommended `VerifyFull`, and `tlsRootCert` for a trusted CA file.
Legacy `tls: true` retains encryption-only `Require`; false/omitted retains
opportunistic `Prefer`. `tlsNoValidate: false` does not authenticate the server.
Remove both legacy flags before setting an explicit mode. Conflicting settings
and previously ignored nonempty client TLS settings now fail startup validation.
**Remove stale client TLS settings when TLS is disabled, and remove
`tlsNoValidate: true` unless legacy `tls: true` is also set.** Whitespace-only
`tlsCert`/`tlsKey` paths now fail validation instead of being silently ignored.
Connection values are passed through `NpgsqlConnectionStringBuilder`, preserving
literal credentials instead of interpreting them as options. Startup diagnostics
use a fixed allowlist without credentials or certificate paths. The root presence
field is `RootCertificatePathConfigured`: it describes a path encoded in the
connection string, not all driver fallback sources. Connection errors include
safe failure categories that distinguish local file access (including PostgreSQL
passfiles), cryptographic material, missing databases, connection limits and server
availability. Generic I/O failures do not imply network or TLS faults. Verifying
modes without an encoded CA path emit a fixed ambient-trust warning. Failed cleanup
cannot leak provider errors or replace
cancellation. Omitted/empty passwords retain environment/passfile fallback.
CA paths do not freeze file contents, and an unset root permits Npgsql to consult
environment/default trust sources at later physical opens. Review the
[migration and trust-source rules](postgres-tls.md) before upgrading.

<a id="unreleased-postgresql-credential-safe-diagnostics"></a>

## v0.4.0-rc.1: PostgreSQL credential-safe diagnostics

The next two paragraphs describe the original PR #142 logging-only change. Its mode and
field contracts are superseded by the [certificate-validation update](#v040-rc1-postgresql-certificate-validation-issue-146):
the current diagnostic reports the effective mode, omits host/database/user strings and adds
root-certificate presence. Connection-open exception details are now omitted as well.

PostgreSQL startup debug logging no longer prints the connection string, which could expose
database and client-certificate passwords. The explicit allowlist contains host, port, database,
user, configured SSL mode, `TlsNoValidate`, command timeout (default: 300 seconds), and four
Boolean presence flags for the password, certificate, key and certificate password.
No credential values or certificate/key paths are included, and control characters are escaped.

These fields describe configuration, not negotiated connection security. `<unset>` means no
SSL mode override was supplied, not that encryption is disabled. Npgsql 9 defaults to `Prefer`:
it allows opportunistic TLS without server-certificate validation, or a plaintext connection.
The `TlsNoValidate` log field reflects the `tlsNoValidate` configuration setting.
Presence flags describe explicit configuration, not file existence or driver/environment credentials.
Certificate/key paths containing only whitespace count as absent. TLS-specific settings are
applied only when `tls` is enabled. In the bundled Npgsql 9 driver, `Require` requires encryption
but **does not validate the server certificate**, regardless of `tlsNoValidate`; see the
[Npgsql SSL mode documentation](https://www.npgsql.org/doc/security.html#encryption-ssltls).
This fix changes neither connection behavior nor schema.

All releases up to and including **v0.3.0** contain the old PostgreSQL startup debug log.
Operators who enabled debug logging should treat retained logs as potentially sensitive,
restrict access, and rotate exposed database or certificate credentials through their normal
credential-management procedure. This fix is limited to that startup diagnostic: configuration
dumps (`-dc`/`--dumpconfig`) and JSON-RPC trace logging can still expose secrets and must not be
treated as safe to publish or collect indiscriminately. Separate hardening is tracked in
[configuration-dump issue #144](https://github.com/NINJAK1DD/miningcore/issues/144) and
[RPC-trace issue #145](https://github.com/NINJAK1DD/miningcore/issues/145).
That historical scope warning is superseded for the dump command by
[credential-safe configuration dumps](#v040-rc1-credential-safe-configuration-dumps) and
[PR #159](https://github.com/NINJAK1DD/miningcore/pull/159); the section also clarifies which older
implementations emitted full dumps versus literal `null`. RPC changes are documented separately
in the candidate's transport/consumer sections above.
Connection-policy follow-ups are tracked separately in
[TLS verification #146](https://github.com/NINJAK1DD/miningcore/issues/146)
and [command-timeout policy #147](https://github.com/NINJAK1DD/miningcore/issues/147).

## v0.3.0 highlights

`v0.3.0` promotes the two v0.3.0 release candidates to the stable minor release. It adds current
DigiByte Odocrypt mining, default Bitcoin direct-coinbase SOLO settlement and a BIP
54-forward-compatible canonical Bitcoin coinbase shape. The release candidates completed the full
automated build, database, packaging, container and portability suites; controlled live-soak
testing also confirmed synchronized daemons, normal miner authorization and accepted-share flow,
direct-SOLO operation, expected BIP 54 presentation and clean accounting logs.

`v0.3.0` changes the default for the exact canonical `bitcoin` template when it uses
`payoutScheme: "SOLO"`: omitting `soloCoinbasePayout` now enables direct settlement. Before
upgrading, every existing Bitcoin SOLO operator must choose one fail-closed path:

- Apply `add_bitcoin_direct_solo.sql`, satisfy the direct-SOLO prerequisites and accept the new
  default. Operators already running direct settlement on RC.2 need no further migration.
- Add `soloCoinbasePayout: false` before starting `v0.3.0` to retain the previous custodial flow;
  no direct-settlement migration is required for that explicit fallback.

The default does not apply to any other coin or payout scheme. Existing Bitcoin relay deployments
must use the explicit `false` fallback because direct settlement does not support relay topologies.
Startup checks payment processing, topology and the complete database contract before reserving
Stratum listeners, so an unprepared upgrade fails closed instead of silently reverting to custody.

Operators upgrading from `v0.3.0-rc.1` should also review the RC.2 Bitcoin coinbase compatibility
change below. Operators upgrading directly from `v0.2.1` or earlier must complete the RC.1 upgrade
boundary and all cumulative migrations.

The cumulative operational changes remain documented in the
[RC.2](#v030-rc2-highlights) and [RC.1](#v030-rc1-highlights) sections. `bip54Coinbase` remains
default-on only for canonical Bitcoin and is independent of the direct-settlement choice.

## v0.3.0-rc.2 highlights

`v0.3.0-rc.2` is the second release candidate for the next minor release. It adds a
BIP 54-forward-compatible canonical Bitcoin coinbase shape for custodial and direct-SOLO pools.
No database migration is required when upgrading from `v0.3.0-rc.1`; retain the existing
configuration unless the temporary compatibility fallback below is needed. Continue treating this
candidate as staging software and complete controlled miner, proxy and daemon testing before using
it for real funds. Operators upgrading directly from `v0.2.1` or earlier must also complete the
`v0.3.0-rc.1` upgrade boundary below, including the optional direct-SOLO migration before enabling
that feature.

Canonical Bitcoin coinbases now use BIP 54-forward-compatible fields by default:
`nLockTime = block height - 1` and `nSequence = 0xfffffffe`. Value-bearing outputs are serialized
before the BIP 141 witness commitment, matching CKPool's operator-facing order. This applies to
existing custodial Bitcoin pools as well as direct-SOLO pools, changes the serialized coinbase
transaction ID and resulting merkle root, and requires no database migration. Other Bitcoin-family
coins retain their previous fields and output order.

The default-on `bip54Coinbase` pool setting may be set to `false` as a temporary compatibility
fallback if a miner or Stratum proxy cannot process the new shape. The fallback restores the full
earlier form: zero locktime and sequence, with the witness commitment before value-bearing outputs.
Startup logs the effective policy. Prefer upgrading the incompatible component and re-enabling the
forward-compatible shape.

The legacy Anokas and Ravencash special case now serializes the complete witness-commitment script
provided by the daemon verbatim. This removes a malformed reconstruction that omitted the required
`OP_RETURN` and push opcode. No configuration or database migration is required.

## v0.3.0-rc.1 highlights

`v0.3.0-rc.1` is the first release candidate for the next minor release. It adds current DigiByte
Odocrypt mining and opt-in Bitcoin direct-coinbase SOLO settlement. Existing Bitcoin SOLO pools
remain custodial unless `soloCoinbasePayout` is explicitly set to `true`; existing DigiByte
operators must review the intentionally breaking template replacement below. Treat this candidate
as staging software, complete the feature-specific commissioning checks, and preserve a tested
database/configuration backup before evaluating it with real daemons or miners.

### Upgrade boundary from v0.2.1

- **Existing pools that leave direct coinbase settlement disabled:** follow the canonical release
  upgrade procedure. No new v0.3.0 database migration is required solely to keep their existing
  payout behavior.
- **Existing Bitcoin databases enabling direct coinbase settlement:** after staging the verified
  candidate and stopping every writer, apply
  `add_bitcoin_direct_solo.sql` from that immutable candidate directory before setting
  `soloCoinbasePayout: true`. Follow the
  [direct-SOLO database migration](bitcoin-direct-solo.md#database-migration).
- **Existing DigiByte configurations:** `digibyte-groestl` is intentionally removed. Select
  `digibyte-odocrypt` only after completing the current-daemon and miner commissioning checks in
  the [DigiByte guide](digibyte.md); the other supported DigiByte algorithms are unchanged.

Once direct work has been accepted, its database and journal evidence creates the forward-only
application boundary described below. Do not test rollback with production direct-settlement
evidence.

### Feature detail

**Opt-in Bitcoin direct-coinbase SOLO:** canonical BTC SOLO pools can set
`soloCoinbasePayout: true` so the block coinbase pays the authorized miner address and each positive
fee/donation recipient directly. Destination-specific jobs bind submission to the exact announced
coinbase; exact integer rounding preserves GBT `coinbasevalue`; final serialized weight is checked
against Bitcoin's consensus limit before work is announced; and every locally validated candidate
stores its exact serialized block and immutable evidence in a durable submission outbox before
daemon submission. Prepared or uncertain entries are replayed idempotently on startup and during
reconciliation, remain silent and non-terminal until observed, and use a bounded three-miss/30-minute
rejection policy. The propagation-critical prepare path performs one bounded database attempt before
immediate fsync recovery-journal fallback rather than delaying `submitblock` through the normal retry
ladder. Known-committed cleanup failures and uncertain commits also retain replay-safe evidence and
defer their database-health fail-stop until after the daemon propagation attempt. An exact
active-chain duplicate with matching coinbase evidence commits `observed-active` and is not replayed
again. Malformed replayable evidence moves to an explicit terminal `quarantined` submission state,
so it remains auditable without poisoning later pool classification, blocking startup or falsely
claiming acceptance. Transient malformed daemon block data is deferred rather than quarantined.
An exact on-chain coinbase transaction or output mismatch remains unsettled and triggers one
administrative alert after a continuous 30-minute grace period; a later exact verification clears
the episode.
Destination-specific jobs keep independent duplicate-share sets. Reusing one solution across
multiple still-valid jobs with identical coinbase data can affect displayed hashrate and VarDiff
statistics, plus display-only pool and miner effort, but cannot create a balance or duplicate
direct-SOLO settlement.
Routine API and terminal-reconciliation projections exclude the large serialized payload,
and the pending classifier returns it only for replayable states; immature observed rows remain
metadata-only. Public block pages now include quarantined rows by default, cap requests at 100 rows,
and reject larger page sizes instead of allowing an unbounded query. Bounded post-maturity block-RPC
reconciliation tracks terminal rows for two difficulty periods without creating a Miningcore
balance or second payment. Existing custodial SOLO remains the default. See the
[Bitcoin direct-SOLO guide](bitcoin-direct-solo.md).

Fresh `createdb.sql` installations and upgraded databases share the same five-state direct-outbox
constraint. A source-contract regression and live PostgreSQL preflight prevent the fresh schema and
idempotent migration from drifting apart.

This is a forward-only application compatibility boundary once direct work has been accepted. Do
not roll the binary back below the release containing this feature when PostgreSQL contains a direct
settlement row **or** any recovery/emergency journal or quarantine may contain an accepted direct
candidate. A zero result from
`SELECT count(*) FROM blocks WHERE settlementmode = 'coinbase-direct'` is not sufficient after a
database-write failure. The dedicated `bitcoin-coinbase-direct` recovery identity and migration's
statement-scoped database guard fail closed against an older importer/updater, but they are not a
substitute for the documented recovery procedure.

**Breaking DigiByte template rename:** current-mainnet support removes `digibyte-groestl` rather
than redirecting it to a different proof of work and replaces that retired Myriad-Groestl catalogue
entry with activation- and schedule-aware `digibyte-odocrypt`. Operators must stop the old pool and
explicitly select and commission a supported current algorithm. The Odocrypt cipher is pinned to
DigiByte Core v9.26.5;
network-specific activation and schedule metadata is validated before startup, template `odokey`
is checked against template time, submitted shares derive their key from submitted header time,
and native known-answer, symbol, relocation and source-built Windows checks protect the packaged
implementation. Windows source builds compile Odocrypt from the reviewed pinned inputs instead of
loading an opaque repository binary. Existing DigiByte SHA-256d, Scrypt, Skein and Qubit templates
remain available. See the [DigiByte operator guide](digibyte.md).

## v0.2.1 hotfix

`v0.2.1` corrects a `v0.2.0` regression affecting Litecoin/Dogecoin merged mining when both pools
use `SOLO`. The merged job calculated a parent reward basis before the manager applied the configured
payout policy, then published that value without the accounting identifier required for pooled
accounting. The recorder failed closed with `Unidentified shares must not carry partial accounting
data`, quarantined the rejected statistical share and stopped the cluster. The hotfix attaches the
parent reward basis only when pooled accounting is selected and defensively clears all accounting
evidence before a `SOLO`/`SOLO` proof crosses the persistence boundary; PPS, PROP and PPLNS
accounting evidence is unchanged. No schema migration or configuration change is required from
`v0.2.0`. Operators running `v0.2.0` with `SOLO`/`SOLO` merged mining should stop the restart loop,
preserve every recovery and quarantine artifact, and deploy `v0.2.1` before resuming merged mining.
Never import a quarantine file with `-rs`.

## v0.2.0 highlights

`v0.2.0` adds transactional Bitcoin-family PPS, independently selected pooled LTC/DOGE
merged-mining schemes, source-verified version-rolling policy, and fail-closed removal of the inert
coin-template `blockSerializer` setting. Review this section before replacing a v0.1.0 binary.

### Upgrade boundary from v0.1.0

- **Existing non-PPS pools and unchanged LTC/DOGE `SOLO`/`SOLO`:** no pooled-accounting feature is
  required, but the canonical v0.2.0 upgrade still applies all three additive, idempotent migrations
  so every upgraded database has the same reviewed schema. Preserve the backup and review custom
  template compatibility.
- **Direct Bitcoin-family PPS or pooled LTC/DOGE accounting:** stop all writers and payout managers,
  verify a backup, and apply the candidate-idempotency, payout-ownership and share-accounting
  migrations.
- **PPS or pooled-accounting relay topology:** upgrade and migrate receivers/recorders before
  senders; do not run mixed accounting wire versions.
- **Custom Bitcoin-family coin templates:** remove inert `blockSerializer` fields and review any
  version-rolling mask against authoritative daemon source.

The new accounting migration is additive, but its liabilities and replay receipts are not
reconstructible from blocks. Do not test rollback by dropping tables. Restore the verified
pre-migration database in an isolated replacement and reconcile post-backup balances and payments
before directing miners or wallets to an older application. Follow the
[PPS guide](pps.md), [database upgrade runbook](database.md#upgrade-an-existing-database), and
[release rollback procedure](#upgrade-or-roll-back).

### Pooled Litecoin–Dogecoin merged-mining accounting and PPS

Litecoin/Dogecoin merged mining now supports independently selected `SOLO`, `PPS`, `PROP` and
`PPLNS` schemes. One accepted proof is carried as a correlated parent/auxiliary envelope and
committed transactionally, so cancellation, relay, recovery or database failure cannot credit only
one chain. Unsupported `PPBS` and `PPLNSBF` combinations still fail before Stratum listeners open.
An enabled PPS pool requires both pool-level and cluster-level payment processing; startup fails
before listeners open when either contract is disabled. Runtime administrative toggles cannot
disable processing for an active PPS pool or activate PPS without the scheduler created at startup;
make those changes through a reviewed configuration and controlled restart.

A production Bitcoin-family PPS implementation creates `(1 - fee) * difficulty / networkDifficulty
* spendableTemplateReward` liability at valid-share commit time. Exact 24-decimal credits,
12-decimal posted balances and per-miner remainders are idempotent across retry and recovery.
Confirmed blocks never double-credit PPS, while stale/orphaned blocks never reverse it; operators
therefore assume block variance, reorg, wallet, liquidity and insolvency risk.

PPS liability evidence is embedded in the accepted envelope so sanitized `-rs` recovery recreates
the exact credits, remainders, balance changes and balances. Accounting persistence is set-based for
normal 250-share batches; legacy ordinary-share COPY remains compatible before the optional
accounting migration. PPS statistical shares and exactly-once receipts now have independent,
documented time-based retention. Block settlement does not truncate the PPS statistical window;
indexed evidence pruning is batch-bounded and retains receipts for one day beyond the accepted
replay horizon. PostgreSQL independently rejects an expired new accounting ID at registration,
closing the relay-queue/pruning race. Candidate selection is partition-safe and a persistent keyset
cursor advances each bounded accounting-group anti-join window past still-referenced receipts, so
one pool's retained shares cannot starve eligible cleanup for another. PPS liabilities are rejected
before admission at PostgreSQL's exact `NUMERIC(38,24)` upper boundary instead of failing later in
the recorder. Sanitized recovery validates the embedded liability against that boundary while
allowing its independently derived zero-fee comparison ceiling to exceed the storage limit.
The cursor is locked and read separately so its bound values produce a composite-index seek rather
than repeatedly filtering the already visited prefix. Startup now verifies the mandatory cursor row
and the exact ascending B-tree index contract, rejecting same-named indexes with an incompatible
access method, ordering, expression, predicate, included column or operator class. The migration
repairs either contract while Miningcore is stopped; repairing the index rebuilds it and can require
a substantial maintenance window on a large accounting table. The configurable, bounded retention
batch defaults to 50,000 rows per table and cycle, keeping ahead of the documented
two-PPS-projection workload at the default payout interval without turning cleanup into an unlimited
transaction. Operators with multiple PPS pools must account for that multiplier before increasing
the batch because the complete maintenance pass is one transaction. Invalid accounting records are
isolated from valid batch siblings and written to a checksum-chained quarantine file for manual
reconciliation instead of
poisoning the recoverable journal; critical notifications distinguish importable and quarantined
evidence and explicitly forbid `-rs` import of quarantine files. Relay receivers validate auxiliary
projections against configured pools during asynchronous startup and expose unsupported wire formats
as a bounded Prometheus counter. Every daemon-accepted direct PPS candidate is synchronously
persisted as an idempotent block-only record before liability construction or relay publication;
direct and merged candidate durability therefore remains independent of accounting success.

Existing databases must apply `add_share_accounting.sql` in addition to the prior AuxPoW and payout
ownership migrations before starting pooled merged mining or direct PPS. Existing SOLO/SOLO
topologies retain their established one-share record and do not require this new migration.
Receiver/recorder nodes must be
upgraded and migrated before relay senders because paired accounting uses a new fail-closed wire
format. See the [merged-mining guide](merged-mining-litecoin-dogecoin.md),
[database runbook](database.md#upgrade-an-existing-database), and updated mixed-scheme example.

### Source-verified Bitcoin-family version rolling

Bitcoin-family templates can now declare an explicit source-reviewed `versionRollingMask` and a
disjoint `versionRollingConsensusMask`. Template loading rejects malformed, zero, oversized,
contradictory and overlapping masks before listeners open; miner requests can only narrow the
pool-owned mask. Lucky Bit joins the strict-chain-ID disabled set, PepePow excludes its two
consensus algorithm bits. Verge, ButKoin, Veles, Litecoin Cash, Maza and PlexHive exclude overlapping
multi-algorithm selectors. DigiByte, Auroracoin, Smileycoin and Pyrk record selectors that remain
entirely below the standard mask. PACcoin remains conservatively disabled because authoritative
source is unavailable. Malformed or disjoint miner masks now receive a fail-closed boolean BIP310
decline, with the specific reason recorded in the pool log rather than returned as a truthy string.
A Bitcoin Core regtest integration test preserves a restricted consensus bit while mining and
submitting a rolled header through the real daemon boundary. See the
[version-rolling audit](version-rolling.md).

### Coin-template `blockSerializer` compatibility

The public `BitcoinTemplate.BlockSerializer` property has been removed because no production code
or supported extension used it to select block serialization. Operator-supplied coin-template files
that contain `blockSerializer`, including case variants, now fail startup with a targeted diagnostic
instead of appearing to configure behavior that Miningcore ignores.

This is a source-compatibility change for external code compiled directly against that property and
a configuration-compatibility change for custom template files containing the stale key. Remove the
field only when the coin uses Miningcore's standard family serializer. A coin that requires
non-standard block framing needs a typed implementation with construction, submission and
daemon-backed serialization tests; renaming or discarding the field is not a substitute.

## v0.1.0 highlights

`v0.1.0` is the first stable release of this fork. It includes the complete RC.13 baseline below,
plus the audited Scrypt catalogue and chain-ID safeguards added during the final soak cycle.

- Eleven researched Bitcoin-family Scrypt definitions add direct and hybrid daemon contracts.
  Independent vectors pin Scrypt and XCCX block identity; serialization tests cover MWEB and the
  timestamp/signature layout of hybrid chains. The
  [Scrypt provenance guide](scrypt-coin-definitions.md) records immutable source revisions and the
  deliberately withheld definitions. Non-Dogecoin AuxPoW support is tracked in
  [issue #113](https://github.com/NINJAK1DD/miningcore/issues/113), while Quai Scrypt remains
  excluded because it requires Quai's WorkObject/SOAP protocol rather than Bitcoin RPC; that work is
  tracked in [issue #111](https://github.com/NINJAK1DD/miningcore/issues/111).

- Dogecoin, Cyberyen, Bells and Namecoin now decline Stratum version-rolling negotiation so miners
  cannot alter consensus-owned chain-ID bits. Existing Dogecoin and Namecoin operators may see
  BIP310 clients fall back to ordinary non-rolling submissions; block-template versions remain
  daemon-owned.

## RC.13 highlights

`v0.1.0-rc.13` expands the audited configuration catalogue and restores concise source-build
progress without adding a database migration.

- Standalone Bitcoin Cash and combined Bitcoin/Bitcoin Cash SOLO examples include isolated RPC,
  P2P and onion-service ports, canonical CashAddr wallets and a BCHN configuration verified against
  the daemon's `getblocktemplate` behavior.
- Every miner-facing example now provides named low- and high-difficulty VarDiff tiers as
  commissioning baselines, alongside reviewed polling, rebroadcast, timeout, payout and banning
  defaults.
- All shipped configurations pass the real schema reader, CLR binding and normal-startup validation;
  additional contracts reject unknown, mis-cased, wrong-family, wrong-scope and wrong-typed
  coin-family extension fields.
- Bitcoin-family `minimumConfirmations` is bound at pool scope, while ZeroMQ notification settings
  remain daemon-scoped. Regression tests reject the ineffective inverse placements.
- Bitcoin Cash address conversion now honors the address supplied to the conversion method instead
  of reusing the pool's configured address.
- Interactive Ubuntu and Debian source builds again show .NET's concise progress and elapsed time.
  A separate private MSBuild log preserves fail-closed warning enforcement and respects the standard
  `MSBUILDTERMINALLOGGER=off` opt-out.

The release-pipeline items are maintainer-facing. Operators should still verify the selected
archive, provenance and host compatibility, and should read the cumulative operational changes
before upgrading from an older release candidate.

## Choose a version

Versions containing a suffix such as `v0.4.0-rc.1` are release candidates. Test them before relying
on them for real funds. A version without a suffix, such as `v0.3.0`, is a stable release and updates
the `latest` container tag.

Open the [releases page](https://github.com/NINJAK1DD/miningcore/releases), choose a version, and
download the archive matching the host and the checksum manifest:

- `miningcore-VERSION-linux-x64-ubuntu-26.04.tar.gz` (choose this on Ubuntu 26.04)
- `miningcore-VERSION-linux-x64-ubuntu-22.04.tar.gz` (choose this on Ubuntu 22.04)
- `SHA256SUMS`

The executable installation examples below use the published stable `v0.3.0`.
For controlled candidate testing, follow the [RC.3 upgrade guide](upgrade-v0.4.0-rc.3.md)
and substitute `v0.4.0-rc.3` only after its release page and required assets are available.

```console
export MININGCORE_VERSION=v0.3.0
MININGCORE_UBUNTU=
MININGCORE_RELEASE_READY=
MININGCORE_INSTALL_READY=
MININGCORE_DOWNLOAD_DIR=
archive=
if [ -r /etc/os-release ]; then
  MININGCORE_HOST_RELEASE="$(
    (. /etc/os-release; printf '%s:%s' "$ID" "$VERSION_ID")
  )"
else
  MININGCORE_HOST_RELEASE=unknown
fi
if [ "$(uname -m)" != x86_64 ]; then
  echo "STOP: prebuilt release archives require x86_64" >&2
else
  case "$MININGCORE_HOST_RELEASE" in
    ubuntu:22.04|ubuntu:26.04)
      export MININGCORE_UBUNTU="${MININGCORE_HOST_RELEASE#ubuntu:}"
      ;;
    *)
      echo "STOP: use the documented source-build path on $MININGCORE_HOST_RELEASE" >&2
      ;;
  esac
fi
if [ -n "$MININGCORE_UBUNTU" ]; then
  archive_name="miningcore-${MININGCORE_VERSION}-linux-x64-ubuntu-${MININGCORE_UBUNTU}.tar.gz"
  if MININGCORE_DOWNLOAD_DIR="$(
    mktemp -d "${TMPDIR:-/tmp}/miningcore-release.XXXXXXXX"
  )"; then
    archive="$MININGCORE_DOWNLOAD_DIR/$archive_name"
    archive_part="${archive}.part"
    checksum_file="$MININGCORE_DOWNLOAD_DIR/SHA256SUMS"
    checksum_part="${checksum_file}.part"
    release_url="https://github.com/NINJAK1DD/miningcore/releases/download/${MININGCORE_VERSION}"
    if curl --fail --location --output "$archive_part" "$release_url/$archive_name" &&
      curl --fail --location --output "$checksum_part" "$release_url/SHA256SUMS" &&
      mv -- "$archive_part" "$archive" &&
      mv -- "$checksum_part" "$checksum_file" &&
      (cd "$MININGCORE_DOWNLOAD_DIR" &&
        sha256sum --ignore-missing --check --strict SHA256SUMS); then
      export MININGCORE_RELEASE_READY=1
      echo "READY: $archive is verified and ready to install"
    else
      echo "STOP: release download or checksum verification failed" >&2
      rm -f -- "$archive" "$archive_part" "$checksum_file" "$checksum_part"
      rmdir -- "$MININGCORE_DOWNLOAD_DIR"
      MININGCORE_DOWNLOAD_DIR=
      MININGCORE_UBUNTU=
      archive=
    fi
  else
    echo "STOP: unable to create private release download directory" >&2
    MININGCORE_DOWNLOAD_DIR=
    MININGCORE_UBUNTU=
    archive=
  fi
fi
```

The host-release check prevents accidental cross-distribution installation. Downloads use unique,
private temporary storage and are renamed from `.part` files only after curl succeeds. This avoids
overwriting unrelated files in the operator's current directory and remains compatible with the
curl version supplied by Ubuntu 22.04. `SHA256SUMS` covers both archives; `--ignore-missing` limits
verification to the selected archive, while `--strict` rejects a malformed checksum line.
Do not continue to the runtime and installation steps unless the block selected an archive and its
checksum verification succeeded. The block deliberately returns to an interactive shell after a
`STOP` message instead of closing an SSH session.

GitHub also publishes build provenance for each archive. If the
[GitHub CLI](https://cli.github.com/) is installed, verify it with:

```console
if [ "${MININGCORE_RELEASE_READY:-}" = 1 ]; then
  gh attestation verify "$archive" --repo NINJAK1DD/miningcore
else
  echo "STOP: no release archive passed the download and checksum gate" >&2
fi
```

## Install runtime dependencies

On the primary Ubuntu 26.04 target, install Canonical's framework and native runtime packages:

```console
sudo apt-get update
sudo apt-get install -y \
  aspnetcore-runtime-10.0 \
  libboost-locale1.90.0 \
  libboost-regex1.90.0 \
  libboost-serialization1.90.0 \
  libgmp10 \
  libsodium23 \
  libzmq3-dev
```

Confirm that both installed shared frameworks meet the release's runtime floor before activation.
If the configured Ubuntu feed lags, follow the supported
[wait-or-private-runtime procedure](dependency-security.md#deployment-when-distribution-packages-lag);
do not mix .NET APT feeds or lower the release's runtime requirements.

`libsodium23` and the versioned Boost/GMP packages are direct runtime-provider declarations.
`libzmq3-dev` is a deliberate exception: the vendored `ZeroMQ.dll` imports `libzmq`, so Linux needs
the unversioned `libzmq.so` symlink supplied by that package; `libzmq5` alone supplies only
`libzmq.so.5`. On supported Ubuntu releases, `libzmq3-dev` also pulls development dependencies,
including `libsodium-dev`, into the final image. This accepted size tradeoff keeps the loader name
distro-managed instead of creating an application-owned symlink; the package list must not be read
as guaranteeing that final images contain no development headers. Every release-affecting pull
request builds both the source and packaged Dockerfiles, checks `ldd -r` provider closure,
and performs a managed ZeroMQ load inside each final image. An uncached dependency build
validates the current apt package names; an APT layer cache hit validates only the previously
installed snapshot, not current archive/package availability. The source dependency warmer
refreshes with `pull` and `no-cache` on relevant pushes to `dev` and weekly on the default
branch once merged. Apt package
names are not OCI image references and therefore remain outside the digest-based release image-pin
monitor.

On the Ubuntu 22.04 compatibility target, enable Canonical's supported .NET backports PPA first:

```console
sudo apt-get update
sudo apt-get install -y software-properties-common
sudo add-apt-repository -y ppa:dotnet/backports
sudo apt-get update
sudo apt-get install -y \
  aspnetcore-runtime-10.0 \
  libboost-locale1.74.0 \
  libboost-regex1.74.0 \
  libboost-serialization1.74.0 \
  libgmp10 \
  libsodium23 \
  libzmq3-dev
```

## Install the archive

Create a dedicated service account, unpack the versioned directory, and point a stable symlink at
it:

```console
MININGCORE_INSTALL_READY=
if [ "${MININGCORE_RELEASE_READY:-}" = 1 ]; then
  release_dir="/opt/miningcore-${MININGCORE_VERSION}-linux-x64-ubuntu-${MININGCORE_UBUNTU}"
  install_miningcore_release() {
    { id -u miningcore >/dev/null 2>&1 ||
      sudo useradd --system --home-dir /var/lib/miningcore \
        --shell /usr/sbin/nologin miningcore; } || return
    sudo mkdir -p /opt /etc/miningcore /var/lib/miningcore /var/log/miningcore || return
    sudo tar -xzf "$archive" -C /opt || return
    test -d "$release_dir" || return
    if [ ! -e /etc/miningcore/config.json ]; then
      sudo cp "$release_dir/config.example.json" /etc/miningcore/config.json || return
    fi
    sudo chown -R miningcore:miningcore /var/lib/miningcore /var/log/miningcore || return
    sudo chown root:miningcore /etc/miningcore || return
    sudo chown root:miningcore /etc/miningcore/config.json || return
    sudo chmod 0750 /etc/miningcore || return
    sudo chmod 0640 /etc/miningcore/config.json || return
    sudo ln -sfnT "$release_dir" /opt/miningcore || return
  }

  if install_miningcore_release; then
    MININGCORE_RELEASE_READY=
    if rm -f -- "$archive" "$checksum_file" &&
        rmdir -- "$MININGCORE_DOWNLOAD_DIR"; then
      MININGCORE_DOWNLOAD_DIR=
      archive=
      checksum_file=
    else
      echo "WARN: remove the verified release files from $MININGCORE_DOWNLOAD_DIR" >&2
    fi
    export MININGCORE_INSTALL_READY=1
    echo "READY: installed $release_dir and updated /opt/miningcore"
  else
    echo "STOP: installation failed; /opt/miningcore was not changed" >&2
  fi
else
  echo "STOP: no release archive passed the download and checksum gate" >&2
fi
```

The stable symlink is changed only after extraction and filesystem setup succeed. On upgrades, the
existing `/etc/miningcore/config.json` is retained; compare it with the new example and apply changes
deliberately. A successful installation also removes the verified archive and checksum workspace;
an explicit warning names the directory if cleanup cannot complete.

The archive's `examples/` directory contains CI-validated direct, multi-coin, merged-mining and
distributed-recorder starting points. They do not replace the live configuration automatically;
choose a topology from `examples/README.md`, stage it separately, and apply local secrets and
network settings deliberately.

Compare the extracted metadata with the binary before changing the live service:

```console
if [ "${MININGCORE_INSTALL_READY:-}" = 1 ] &&
    [ -n "${release_dir:-}" ] && [ -d "$release_dir" ]; then
  cat "$release_dir/BUILD-INFO"
  LD_LIBRARY_PATH="$release_dir" "$release_dir/Miningcore" --version
else
  echo "STOP: no release from this installation run is available to verify" >&2
fi
```

`BUILD-INFO` must name the selected release, matching Ubuntu target, and source commit. Releases
published after the version-reporting validation was introduced must report the same semantic
version (without the tag's leading `v`) and full commit SHA. Older releases, including
`v0.1.0-rc.2`, can show the legacy `0.1.0.0-BRANCH` format; match their full embedded SHA to
`BUILD-INFO` instead. A branch label such as `dev` is not sufficient release provenance by itself.

Edit `/etc/miningcore/config.json`. Replace every `CHANGE_ME` value and use absolute writable paths
for service state:

```json
"logging": {
  "logBaseDirectory": "/var/log/miningcore"
},
"shareRecoveryFile": "/var/lib/miningcore/recovered-shares.txt"
```

Keep RPC, wallet, database and notification credentials out of the installation directory and out
of source control.

## Prepare PostgreSQL

For a new database, use the packaged schema:

```console
MININGCORE_DATABASE_READY=
role_exists=
database_exists=
if role_exists="$(sudo -u postgres psql -X -A -t -v ON_ERROR_STOP=1 \
     -d postgres -c "SELECT 1 FROM pg_roles WHERE rolname = 'miningcore';")" &&
   database_exists="$(sudo -u postgres psql -X -A -t -v ON_ERROR_STOP=1 \
     -d postgres -c "SELECT 1 FROM pg_database WHERE datname = 'miningcore';")"; then
  if [ "$role_exists" = 1 ] || [ "$database_exists" = 1 ]; then
    echo "STOP: the miningcore role or database already exists; use the upgrade runbook" >&2
  elif sudo -u postgres createuser --pwprompt miningcore &&
       sudo -u postgres createdb --owner=miningcore miningcore &&
       sudo -u postgres psql --single-transaction -v ON_ERROR_STOP=1 \
         -d miningcore -f /opt/miningcore/migrations/createdb.sql &&
       psql -h 127.0.0.1 -U miningcore -d miningcore \
         -c 'SELECT current_database(), current_user;'; then
    export MININGCORE_DATABASE_READY=1
    echo "READY: created and verified the miningcore database"
  else
    echo "STOP: database provisioning failed; inspect PostgreSQL before retrying" >&2
  fi
else
  echo "STOP: unable to inspect existing PostgreSQL roles and databases" >&2
fi
```

On a successful fresh provision, the commands prompt for a new role password without placing it on
the command line, the final query must report database and user `miningcore`, and the block exports
`MININGCORE_DATABASE_READY=1`. If either object already exists, the block stops before creation or
schema import; use the existing-database procedure below instead.

For an existing database, stop all Miningcore writers and payout managers, take a tested backup,
and apply the migrations required by the release before starting the new binary. Read the packaged
`docs/database.md`; do not blindly rerun `createdb.sql` over an existing database.

## Install the systemd service

The supplied unit directly supervises Miningcore, runs it as the unprivileged `miningcore` user, and
allows 90 seconds for the application's bounded clean shutdown and durable recovery-state margin:

```console
sudo cp /opt/miningcore/systemd/miningcore.service /etc/systemd/system/miningcore.service
sudo mkdir -p /etc/miningcore
sudo install -m 0600 -o root -g root /dev/null \
  /etc/miningcore/miningcore.env
token="$(openssl rand -hex 32)"
printf 'MININGCORE_ADMIN_API_TOKEN=%s\n' "$token" |
  sudo tee /etc/miningcore/miningcore.env >/dev/null
unset token
sudo systemctl daemon-reload
```

Before enabling Miningcore with a local database, configure
[PostgreSQL startup/shutdown ordering](systemd-postgresql-ordering.md). The v0.3.0 archives predate
the helper; use the [manual setup](systemd-postgresql-ordering.md#manual-setup-including-v030) for
that release. Archives from the release containing this change onward include the helper, which
must run after installing/reloading the unit and before enabling Miningcore:

```console
sudo /opt/miningcore/systemd/configure-postgresql-ordering.sh
```

Resolve any error or multiple-cluster ambiguity and verify the selected unit serves Miningcore's
database before continuing. Once a unit is selected, use `--dry-run` to inspect current dependencies;
for reviewed intentional extras such as an exporter, see the ordering guide's exact-name
`--allow-remaining UNIT` option. Remove obsolete cluster references instead of acknowledging them.
For remote databases, follow the guide's remote setup and explicit
removal guidance instead. Rerun the helper whenever the PostgreSQL major version or cluster unit
name changes; on v0.3.0, update the manual drop-in and reload systemd.

After the applicable ordering setup and verification succeed:

```console
sudo systemctl enable --now miningcore
sudo systemctl status miningcore
sudo journalctl -u miningcore -f
```

The unit expects `/opt/miningcore` and `/etc/miningcore/config.json`. It creates writable
`/var/lib/miningcore` and `/var/log/miningcore` directories through systemd. If startup fails, read
the complete journal before restarting; repeated restarts do not repair missing migrations or bad
daemon credentials. For a local database, stop Miningcore before PostgreSQL so the payout manager
can release its durable owner cleanly. If ownership remains after a database-session or process
loss, use the guarded [payout-manager recovery runbook](database.md#recover-payout-manager-ownership-safely).

## Upgrade or roll back

Choose the target release's upgrade route **before stopping any service**.

### Upgrade to published stable v0.3.0

The default download selection in this guide remains v0.3.0. To upgrade an older
installation to that stable version, use the
[v0.3.0 archive upgrade procedure](https://github.com/NINJAK1DD/miningcore/blob/dd86092d2616b5ad7023382e1bdd95b59bfa548a/docs/releases.md#upgrade-or-roll-back)
from its immutable release source, or the matching verified v0.3.0 archive's
`INSTALL.md`. Follow that version's configuration, backup, ordered migration and
activation requirements using its own files. It does not use
`MININGCORE_MIGRATION_PLAN` or the new RC.1 ownership preflight files; those files
are not present in v0.3.0 archives. Do not run the RC.1 block below against them.

### Upgrade to v0.4.0-rc.3

Follow the [RC.3 staging, database decision and soak procedure](upgrade-v0.4.0-rc.3.md).
The RC.1 activation block below is not a general-purpose upgrader.

### Upgrade to v0.4.0-rc.2

Use the [RC.2 operator checklist](upgrade-v0.4.0-rc.2.md); the older RC.1 block
cannot install the database-wide wallet controls. Do not change its version guard.

### Upgrade to v0.4.0-rc.1

The executable block below is **only for v0.4.0-rc.1 archives**. Explicitly select
that version in [Choose a version](#choose-a-version) only after its assets are
published, then complete the download/identity verification. The stable default
is intentionally not changed. Other releases must use their own upgrade runbooks.

For v0.3.0-to-v0.4.0-rc.1 upgrades, select the
[release-specific migration path](upgrade-v0.4.0-rc.1.md#database-migration-matrix)
first. For an otherwise complete v0.3.0 accounting schema, select the standalone
[`add_pps_arithmetic_version.sql`](pps-arithmetic-migration.md#explicit-one-way-activation)
path, not cumulative reinstallation. The cumulative path is for databases
missing earlier prerequisites or an explicitly reviewed accounting-ownership repair.
An already prepared, unchanged SOLO/SOLO deployment
selects the no-migration path. All paths also follow the
[RC.1 cutover checklist](upgrade-v0.4.0-rc.1.md#staging-and-cutover).

If this maintenance changes the PostgreSQL major version or cluster unit name, follow the
[ordering upgrade procedure](systemd-postgresql-ordering.md#postgresql-upgrades-and-removal) before
starting Miningcore. Start/select the replacement database service and rerun the helper with its
explicit `--unit` (or update the manual v0.3.0 drop-in), then verify both dependencies. For a
confirmed local-to-remote migration, use `--remove` and verify the remaining drop-ins.

For a major-runtime upgrade from .NET 6, use the more detailed
[.NET 6 to .NET 10 migration guide](dotnet-6-to-10-migration.md). The sequence below is the shorter
procedure for routine upgrades after the deployment layout and runtime are already suitable.

1. Back up the configuration and recovery journal.
2. Download and verify the new archive using [Choose a version](#choose-a-version).
3. Extract and verify the candidate in its immutable versioned directory without changing
   `/opt/miningcore`.
4. Stop every Miningcore writer using the database, including share-relay senders, receivers,
   recorders and recovery importers on every node, and confirm no other payout manager owns the same
   pools/database.
5. Back up PostgreSQL and prove the backup inventory is readable.
6. Apply release-specific migrations from the candidate's `migrations` directory.
7. Change `/opt/miningcore` only after every migration succeeds.
8. Start Miningcore and inspect its startup, daemon-sync, recorder, and payout-manager logs.

The `systemctl` command below stops only the supplied local `miningcore.service`. Before running the
block, stop any differently named service or remote node that writes the same database, especially
share-relay senders, receivers and recorders, recovery importers and payout managers. The block
cannot verify or stop those external writers for you.

Run this block in the same shell as the successful download-and-verification block. It consumes that
block's readiness latch and archive path. Before running it, explicitly set
`MININGCORE_MIGRATION_PLAN` in this shell to one of:

- `none`: the selected release's matrix requires no new SQL and all earlier
  prerequisites are installed (including unchanged v0.3.0 BTC SOLO or LTC/DOGE SOLO/SOLO).
- `pps-arithmetic`: a complete v0.3.0 PPS or pooled merged accounting schema needs
  only the standalone arithmetic migration. The four accounting tables must have
  the same non-superuser application owner as `shares`; the read-only preflight
  below enforces this before the migration. Retaining version 0 still requires it.
- `cumulative`: earlier AuxPoW/ownership/accounting prerequisites are missing,
  or an administrator has explicitly selected the accounting-ownership repair
  described in the [ownership procedure](pps-arithmetic-migration.md#standalone-ownership-precondition).
  Do not use this path merely to replace an already prepared, owner-aligned schema.

For example, `MININGCORE_MIGRATION_PLAN=none` selects the no-SQL path
without editing the activation block. There is deliberately no default or automatic
fallback. Each attempt consumes and unsets this selection, including on failure;
select it again deliberately before another attempt. Other release-specific
requirements (such as [enabling Pearl, step 5](pearl-pool-guide.md#1-prepare-the-software-and-wallet))
need a separately reviewed migration plan; do not select `none` to bypass them.

If a check stops this procedure, use [When an RC.1 upgrade stops](troubleshooting.md#when-an-rc1-upgrade-stops).
The output identifies the failed step and what this block has attempted. Keep the
first underlying error private for diagnosis; do not bypass a check to continue.

### Resolve the release source commit

Also set `MININGCORE_EXPECTED_SOURCE_COMMIT` to the full lowercase source SHA
established independently from the selected release's verified tag or build
provenance. This is the source commit identifier, not the archive's SHA256 checksum.
If you cannot verify it, ask the release operator before running the upgrade.
Do not obtain this expected value from the extracted BUILD-INFO or
from the candidate binary itself. The block compares all three identities before
shutdown; it never treats an internally consistent archive as its own trust source.

After selecting and verifying the release archive, run this lookup in the same
shell. It requires Git (`sudo apt-get install git` on supported Ubuntu hosts), but
does not require a repository checkout. It requests only the annotated tag's **peeled commit**, not the tag object's
SHA. An unpeeled `refs/tags/<version>` lookup returns a different object for an
annotated tag and must not supply the expected commit.

```console
MININGCORE_EXPECTED_SOURCE_COMMIT=
if test -n "${MININGCORE_VERSION:-}" &&
   release_source_ref=$(git ls-remote --exit-code --tags https://github.com/NINJAK1DD/miningcore.git \
     "refs/tags/${MININGCORE_VERSION}^{}") &&
   test "$(printf '%s\n' "$release_source_ref" | cut -f2)" = "refs/tags/${MININGCORE_VERSION}^{}" &&
   release_source_sha=$(printf '%s\n' "$release_source_ref" | cut -f1) &&
   printf '%s\n' "$release_source_sha" | grep -Eqx '[0-9a-f]{40}([0-9a-f]{24})?'; then
  MININGCORE_EXPECTED_SOURCE_COMMIT=$release_source_sha
  printf 'Expected release source commit: %s\n' "$MININGCORE_EXPECTED_SOURCE_COMMIT"
else
  printf '%s\n' 'STOP: could not resolve the selected annotated release tag; check release availability and network access. Do not substitute BUILD-INFO.' >&2
  false
fi
```

This lookup trusts GitHub over TLS; it is not signature verification. A missing or
lightweight tag has no peeled reference and fails closed, as do lookup errors or
ambiguous output. For stronger verification, fetch the selected tag into a trusted
checkout, run `git verify-tag "$MININGCORE_VERSION"` using an independently trusted
maintainer key, then compare `git rev-parse "${MININGCORE_VERSION}^{commit}"` with
the resolved SHA. Alternatively, cross-check it against the source commit in the
verified `gh attestation verify` output from the archive-verification step. Never
weaken verification or copy the candidate's metadata to resolve a disagreement.
See [Git's reference-output documentation](https://git-scm.com/docs/git-ls-remote#_output).

After successful resolution, run the following upgrade block in that same shell:

```console
umask 077
MININGCORE_UPGRADE_READY=
upgrade_backup=
miningcore_migration_plan=${MININGCORE_MIGRATION_PLAN:-}
unset MININGCORE_MIGRATION_PLAN
miningcore_upgrade_step=archive-readiness
miningcore_service_state='no stop requested by this block'
miningcore_schema_state='no schema-changing SQL attempted by this block'
report_upgrade_stop() {
  printf 'STOP: %s\nFailed step: %s\nService: %s\nSchema: %s\n' \
    "$1" "$miningcore_upgrade_step" "$miningcore_service_state" "$miningcore_schema_state" >&2
  printf '%s\n' 'HELP: Open docs/troubleshooting.md#when-an-rc1-upgrade-stops in this release.' >&2
  return 1
}
if [ "${MININGCORE_RELEASE_READY:-}" != 1 ]; then
  report_upgrade_stop 'no verified release archive is available to upgrade'
elif [ "${MININGCORE_VERSION:-}" != v0.4.0-rc.1 ]; then
  miningcore_upgrade_step=release-version
  report_upgrade_stop "this upgrade block is only for v0.4.0-rc.1; use the selected release's upgrade guide"
elif [ "$miningcore_migration_plan" != none ] &&
     [ "$miningcore_migration_plan" != pps-arithmetic ] &&
     [ "$miningcore_migration_plan" != cumulative ]; then
  miningcore_upgrade_step=migration-plan
  report_upgrade_stop 'explicitly select the reviewed migration plan'
elif ! printf '%s\n' "${MININGCORE_EXPECTED_SOURCE_COMMIT:-}" | grep -Eqx '[0-9a-f]{40}([0-9a-f]{24})?'; then
  miningcore_upgrade_step=release-source
  report_upgrade_stop 'set the independently verified full source SHA for this release'
elif [ "${MININGCORE_UBUNTU:-}" != 22.04 ] && [ "${MININGCORE_UBUNTU:-}" != 26.04 ]; then
  miningcore_upgrade_step=release-target
  report_upgrade_stop 'select the verified Ubuntu 22.04 or 26.04 archive matching this host'
else
  release_dir="/opt/miningcore-${MININGCORE_VERSION}-linux-x64-ubuntu-${MININGCORE_UBUNTU}"

  stage_miningcore_candidate() {
    miningcore_upgrade_step=candidate-directory
    if sudo test -e "$release_dir"; then
      echo "STOP: candidate directory already exists; inspect it before retrying" >&2
      return 1
    fi
    miningcore_upgrade_step=staging-directory
    sudo mkdir -p /opt || return
    miningcore_upgrade_step=archive-extraction
    sudo tar -xzf "$archive" -C /opt || return
    miningcore_upgrade_step=migration-files
    test -d "$release_dir/migrations" || return
    miningcore_upgrade_step=share-owner-file
    test -r "$release_dir/scripts/release/check-share-owner.sql" || return
    miningcore_upgrade_step=arithmetic-owner-file
    test -r "$release_dir/scripts/release/check-pps-arithmetic-ownership.sql" || return
    miningcore_upgrade_step=selected-migration-files
    case "$miningcore_migration_plan" in
      none) ;;
      pps-arithmetic)
        test -r "$release_dir/migrations/add_pps_arithmetic_version.sql" || return ;;
      cumulative)
        test -r "$release_dir/migrations/add_auxpow_block_idempotency.sql" &&
        test -r "$release_dir/migrations/add_payout_manager_ownership.sql" &&
        test -r "$release_dir/migrations/add_share_accounting.sql" || return ;;
    esac
    miningcore_upgrade_step=build-info
    build_info=$(cat "$release_dir/BUILD-INFO") || return
    recorded_version=$(printf '%s\n' "$build_info" | sed -n 's/^Version: //p') || return
    recorded_target=$(printf '%s\n' "$build_info" | sed -n 's/^Target: //p') || return
    recorded_commit=$(printf '%s\n' "$build_info" | sed -n 's/^Source commit: //p') || return
    miningcore_upgrade_step=candidate-identity
    test "$recorded_version" = "$MININGCORE_VERSION" &&
      test "$recorded_target" = "Ubuntu $MININGCORE_UBUNTU x64" &&
      test "$recorded_commit" = "$MININGCORE_EXPECTED_SOURCE_COMMIT" || return
    miningcore_upgrade_step=candidate-version
    candidate_version_output=$(LD_LIBRARY_PATH="$release_dir" "$release_dir/Miningcore" --version) || return
    candidate_version_line=$(printf '%s\n' "$candidate_version_output" | tail -n 1) || return
    test "$candidate_version_line" = "${MININGCORE_VERSION#v} [$MININGCORE_EXPECTED_SOURCE_COMMIT]" || return
  }

  if stage_miningcore_candidate; then
    reserve_upgrade_backup() {
      miningcore_upgrade_step=backup-location
      upgrade_backup_dir=$(mktemp -d "$HOME/miningcore-before-${MININGCORE_VERSION}.XXXXXXXX") || return
      upgrade_backup="$upgrade_backup_dir/miningcore.dump"
      printf 'Backup destination (may be incomplete): %s\n' "$upgrade_backup"
    }
    apply_selected_migrations() {
      case "$miningcore_migration_plan" in
        none) return 0 ;;
        pps-arithmetic)
          miningcore_upgrade_step=arithmetic-owner-preflight
          sudo -u postgres psql -X -v ON_ERROR_STOP=1 -d miningcore \
            -f "$release_dir/scripts/release/check-pps-arithmetic-ownership.sql" &&
          miningcore_upgrade_step=arithmetic-migration &&
          miningcore_schema_state='migration SQL attempted; changes may have committed' &&
          sudo -u postgres psql -X -v ON_ERROR_STOP=1 -d miningcore \
            -f "$release_dir/migrations/add_pps_arithmetic_version.sql" ;;
        cumulative)
          miningcore_upgrade_step=share-owner-preflight
          sudo -u postgres psql -X -v ON_ERROR_STOP=1 -d miningcore \
            -f "$release_dir/scripts/release/check-share-owner.sql" &&
          miningcore_upgrade_step=auxpow-migration &&
          miningcore_schema_state='migration SQL attempted; changes may have committed' &&
          sudo -u postgres psql -X -v ON_ERROR_STOP=1 -d miningcore \
            -f "$release_dir/migrations/add_auxpow_block_idempotency.sql" &&
          miningcore_upgrade_step=payout-ownership-migration &&
          sudo -u postgres psql -X -v ON_ERROR_STOP=1 -d miningcore \
            -f "$release_dir/migrations/add_payout_manager_ownership.sql" &&
          miningcore_upgrade_step=accounting-migration &&
          sudo -u postgres psql -X -v ON_ERROR_STOP=1 -d miningcore \
            -f "$release_dir/migrations/add_share_accounting.sql" ;;
        *) return 1 ;;
      esac
    }
    if reserve_upgrade_backup &&
       miningcore_upgrade_step=service-stop &&
       miningcore_service_state='stop requested; completion unconfirmed' &&
       sudo systemctl stop miningcore &&
       miningcore_service_state='stop confirmed by systemctl' &&
       miningcore_upgrade_step=database-backup &&
       (set -C; sudo -u postgres pg_dump -Fc -d miningcore > "$upgrade_backup") &&
       miningcore_upgrade_step=backup-inventory &&
       pg_restore --list "$upgrade_backup" > /dev/null &&
       apply_selected_migrations &&
       miningcore_upgrade_step=activation &&
       sudo ln -sfnT "$release_dir" /opt/miningcore; then
      MININGCORE_RELEASE_READY=
      export MININGCORE_UPGRADE_READY=1
      echo "READY: completed $miningcore_migration_plan plan and activated $release_dir"
      echo 'Service remains stopped. Follow the documented startup and validation checks before moving miners.'
    else
      report_upgrade_stop 'upgrade failed; candidate activation is not confirmed. Keep Miningcore stopped until the database and candidate are reconciled'
    fi
  else
    report_upgrade_stop 'candidate staging failed; /opt/miningcore was not changed'
  fi
fi
```

The cumulative `add_share_accounting.sql` path includes `add_pps_arithmetic_version.sql`;
follow the [PPS arithmetic rollout](pps-arithmetic-migration.md) before opting in to version 1.
Before any cumulative migration, `check-share-owner.sql` rejects superuser-owned
`shares` without requiring accounting tables to exist. It does not align owners,
grant privileges or replace the startup schema checks. Reconcile that owner
explicitly before retrying; neither migration plan repairs it automatically.
The exact-version gate runs before staging or database access. Staging also checks
that both packaged ownership preflights are readable before stopping the service;
a missing file is an incomplete candidate, never permission to skip a safety check.
The selected plan's migration SQL must also be readable before shutdown. Metadata
version, Ubuntu target and source SHA must match the selected release and the
independent expected SHA; the binary's final version line must match that version
and SHA exactly. Duplicate/missing identity fields are rejected, not guessed.

Each attempt reserves a new private backup directory before shutdown. The dump is
created without overwriting an existing file, and its destination is printed
before the dump runs. Preserve that directory on success or failure; a failed
dump may leave an incomplete file. Neither an earlier backup nor a failed
attempt's evidence is deleted automatically. Keep backup paths private when
sharing diagnostics, and establish a restorable backup before migrations.

Start the service only when the block prints `READY` and exports
`MININGCORE_UPGRADE_READY=1`. The old symlink remains intact after a staging, backup or migration
failure. If a migration committed before a later step failed, do not restart the old binary merely
because its symlink remains; follow the rollback boundary below or complete the reviewed upgrade.
Every failed branch returns nonzero without exiting an interactive shell. Automation
must require both success status and the readiness latch; a failure is never permission
to restart the old binary against a possibly changed database. A failed symlink command
does not establish successful activation: inspect the actual link before recovery.

If application rollback is necessary, stop the service and repoint the symlink to the previous
directory. Database migrations may not be reversible; restore the matching backup when the release
notes or migration guide requires it. Never run old and new payout managers concurrently.

## Use the GitHub Container Registry image

Release images are published for Linux AMD64 at
`ghcr.io/ninjak1dd/miningcore`. Pin a published stable version in production rather than `latest`.
Release candidates are for controlled validation, not the default production install.

The setup block below is for a new container installation only. It downloads a configuration
and creates an administrative token. Existing operators must not run it over their configuration
or environment file. For RC.3 follow the [candidate cutover](upgrade-v0.4.0-rc.3.md#stage-and-cut-over);
for RC.2 follow the [coordinated rollout](upgrade-v0.4.0-rc.2.md);
for RC.1 use its [container upgrade path](upgrade-v0.4.0-rc.1.md#container-upgrades).
Retain mounts, credentials and persistent state in every case.

```console
export MININGCORE_VERSION=v0.3.0  # Replace with the published release you selected.
sudo mkdir -p /etc/miningcore /var/lib/miningcore
sudo curl -fL \
  "https://raw.githubusercontent.com/NINJAK1DD/miningcore/${MININGCORE_VERSION}/config.example.json" \
  -o /etc/miningcore/config.json
sudo chown root:10001 /etc/miningcore/config.json
sudo chmod 0640 /etc/miningcore/config.json
sudo install -m 0600 -o root -g root /dev/null \
  /etc/miningcore/miningcore.env
token="$(openssl rand -hex 32)"
printf 'MININGCORE_ADMIN_API_TOKEN=%s\n' "$token" |
  sudo tee /etc/miningcore/miningcore.env >/dev/null
unset token
sudo chown 10001:10001 /var/lib/miningcore
sudo docker pull "ghcr.io/ninjak1dd/miningcore:${MININGCORE_VERSION}"
sudo docker run -d \
  --name miningcore \
  --restart unless-stopped \
  --env-file /etc/miningcore/miningcore.env \
  -p 4000:4000 \
  -p 3032:3032 \
  -v /etc/miningcore/config.json:/etc/miningcore/config.json:ro \
  -v /var/lib/miningcore:/var/lib/miningcore \
  "ghcr.io/ninjak1dd/miningcore:${MININGCORE_VERSION}"
```

Publish every API and Stratum port used by your configuration. The container runs as fixed non-root
UID/GID `10001`; its configuration and state mounts must be readable/writable by that identity. Its
`127.0.0.1` is the container itself, so database and daemon endpoints must be reachable
from the container network.

## Operational and compatibility changes

Review these release-specific changes before upgrading an existing pool. New installations can
return to them after completing the deployment steps above.

PostgreSQL startup debug-log filters must now match `Using PostgreSQL persistence ` instead of
`Using postgres connection string:`. The new single-line JSON diagnostic intentionally omits
credential values; see [credential-safe diagnostics](#v040-rc1-postgresql-credential-safe-diagnostics).

### Ubuntu 26.04 primary release and source-build support

The repository now includes `build-ubuntu-26.04.sh` and a dedicated Ubuntu 26.04 source-build CI
lane. Ubuntu 26.04 is now also the primary prebuilt archive, container base, and Linux development
target. The native sources build with GCC 15 and Boost 1.90: the CryptoNight interfaces use explicit
byte-output conversions and POSIX declarations, the CryptoNote library uses C++14 with its direct
Boost MPL dependency, and obsolete Boost.System linkage has been removed from CryptoNote and
ZanoNote. ZanoNote also uses the current Boost.Asio `io_context` and Boost.UUID initialization
forms.

The Linux native build driver now propagates each component failure explicitly and stops before a
later component can hide an incomplete build. The Ubuntu 26.04 validation publishes the shared
native-library inventory also required by release packaging, checks x86-64 architecture, managed
exports and dynamic relocation providers, and runs targeted CryptoNote, Flex, yescrypt and ZanoNote
load tests against the freshly built libraries. It also exercises version/help/schema paths and
reaches a controlled startup safety boundary. Ubuntu 24.04 retains required source-build
validation, and an official compatibility archive remains independently built and fully tested on
Ubuntu 22.04 x64. Do not deploy the 26.04 archive on an older host; select the matching archive or
build from source.

Supported source-build helpers force stable English diagnostics and fail if the compiler or build
system emits a warning. The normal pull-request build and source-container build enforce the same
contract, while managed warnings are also promoted structurally to errors. The warning cleanup
repairs the reported managed-code and native-library findings instead of hiding them globally,
including undefined behavior in CryptoNight, Argon2, Ethash, Xelis, Verus and libkeccak code. The
CryptoNight soft-shell buffer defect was in a currently unregistered algorithm path, but is fixed
to keep that native implementation memory-safe if it is enabled later.

In an interactive terminal, the source-build helpers show .NET's concise progress and elapsed-time
display. Warning enforcement uses a separate private normal-verbosity MSBuild log, which is audited
after a successful build and removed when the helper exits. Redirected and non-interactive runs use
.NET's conventional output automatically. Operators may also set `MSBUILDTERMINALLOGGER=off`
without the helpers overriding that standard opt-out. A missing or empty audit log fails the build
closed.

Three Linux hashing defects are corrected and deserve particular attention from operators:

- Argon2d previously left `blake2b_long` unresolved in `libmultihash.so`. Calling `argon2d250`,
  `argon2d500`, `argon2d1000` or `argon2d16000` could therefore terminate Miningcore on the first
  hash. The implementation is now linked into the library, uses a collision-resistant internal
  symbol name, clears its working state and is pinned by a known-answer test independently checked
  against a reference Argon2 implementation.
- Allium was registered and exported, but its implementation object was absent from
  `libmultihash.so`. An Allium share could therefore terminate Miningcore on the first hash. The
  implementation is now linked and pinned by a vector independently cross-checked against the
  Garlicoin project's published `allium-hash` package.
- Xelis v1 on a CPU without AES-NI previously called unavailable OpenSSL symbols and implemented a
  full AES block encryption where the mining algorithm requires one AES round. The portable path
  now uses the same single-round operation as Xelis v2. A no-AES build and known-answer test run on
  every supported Linux lane; AES-capable lanes additionally compare it directly with AES-NI.

All packaged Linux hashing libraries now link with `-Wl,--no-undefined`. CryptoNote explicitly
links its Boost.Regex, OpenSSL and libsodium providers and includes its parsing-only Miningcore
stubs; Dero includes HighwayHash's runtime instruction-set resolver; and ZanoNote includes the
cryptographic and proof objects its parsing exports reference. This closes latent load-time failures
that were previously outside the strict `libmultihash.so` boundary. CryptoNote's Bulletproof and
Bulletproof+ sizing helpers now reject malformed proof shapes without throwing, every exported C ABI
entry point catches native exceptions, and isolated hostile miner-transaction vectors prevent a
daemon-supplied block template from unwinding C++ through P/Invoke. The managed fast-hash declaration
also returns `void`, matching `cn_fast_hash_export` exactly instead of ignoring a synthetic integer.

Release and source-build validation derives every `DllImport` and `LibraryImport` from all managed
native-wrapper sources, tolerating formatting changes while failing if any attribute cannot be
parsed unambiguously. Each wrapper must map to exactly one library in
`scripts/release/linux-native-libraries.txt`, every listed library must have exactly one wrapper,
and every managed entry point must be a callable function in that library's dynamic export table.
Nonliteral library or entry-point expressions and conditional imports inside the reviewed `Native`
directory fail structurally instead of being guessed. A separate lightweight scan rejects direct
literal imports of packaged libraries elsewhere in source-controlled application code without
applying the wrapper grammar to unrelated operating-system P/Invokes. The shared attribute grammar
recognizes qualified and aliased `DllImport`/`LibraryImport` names, attribute targets and lists,
positional or correctly named constructor arguments (including C# verbatim identifiers), and both
extensionless and exact `.so` library names regardless of line layout. The Unix loader variations
`libname`, `libname.so`, `name` and `name.so` map to one canonical inventory entry; an ambiguous
mapping fails structurally. Outside the reviewed directory, a relative or absolute path is rejected
when its basename matches any of those forms.
Reviewed wrappers may not use paths. Generated `bin` and `obj` trees are excluded so a future
`LibraryImport` source generator cannot create a false duplicate contract.

Provider-aware `ldd -r` and weak-import inspection then reject missing dependencies and unresolved
native-to-native relocations for every artifact. ELF version suffixes are normalized before matching
the narrow standard-toolchain weak-symbol allowlist and the exception manifest, whose entries must
use canonical unversioned symbol names. Missing, symlinked or otherwise non-regular inputs, malformed
tool output and failed inspection tools also fail closed. Contract mismatches use status 1; defects
in the validator input or inspection process use status 70. The validator supports a precise,
per-library JSON exception manifest for a future genuinely optional provider, but the current release
has no exceptions; any configured exception must be observed or validation rejects it as stale.

When adding a Linux native library, add its sorted filename to the inventory, give it one managed
wrapper with literal library and entry-point names, export every imported symbol, and link the
shared object with `-Wl,--no-undefined`. Add all direct provider libraries and implementation
objects to its Makefile rather than relying on another plugin to have been loaded first. The
previous sibling-plugin assumption is deliberately reversed: each packaged shared object must now
prove its provider closure independently, regardless of library load order. The
hermetic symbol-contract suite automatically discovers new wrappers and tests missing exports,
unresolved providers, malformed inputs, exact exception scoping and stale exceptions. The Ubuntu
22.04 and 26.04 release artifacts and Ubuntu 24.04 and 26.04 source builds run the same real-artifact
contract before packaging or smoke testing.

The four Ethash-family libraries run synthetic light-cache vectors that exercise the corrected
temporary-node lifetime without allocating a production-size DAG. Those vectors pin stability;
separate development-versus-corrected-build comparison found the digests identical, confirming
that the lifetime repair is output-neutral. The Ubuntu native-vector lanes also run RandomX and
RandomARQ known-answer tests against the exact patched release artifacts. The pinned RandomX-family
sources are verified by SHA-256 before patches are applied. Raising their CMake policy floor to 3.10
selects CMake's newer policy defaults through that version; the native vectors protect the hashing
contract.

The Equihash memory-cleanse helper now compiles correctly on Windows and uses guaranteed volatile
byte stores on non-Windows targets. This removes its undeclared OpenSSL dependency without relying
on taking the address of a C++ standard-library function.

For diagnosis on a future, unsupported compiler only, an operator may set
`MININGCORE_ALLOW_BUILD_WARNINGS=1` when invoking a user-facing source-build helper. The warnings
remain visible and the helper labels the result unsuitable for release. This override cannot bypass
an unreadable audit log and applies only to the post-build native/compiler/build-system diagnostic
audit. Managed compiler warnings and NuGet security advisories remain errors and cannot be bypassed
with this variable. The override is never enabled by CI or release packaging; resolve every warning
before deploying the artifact.

### Security: administrative API bearer authentication and safe verbs

Every `/api/admin` request now requires both the existing source-IP whitelist and a bearer token
provided through the `MININGCORE_ADMIN_API_TOKEN` environment variable. The secret is deliberately
not accepted in `config.json`. It must contain exactly 64 hexadecimal characters. If it is missing
or malformed, Miningcore keeps mining and public API services online but returns `503 Service
Unavailable` for administrative routes. Admin routes emit no CORS headers, and operators must never
expose the token to a browser or public WebUI.

Before upgrading, generate and provision a token using the
[administrative API security guide](admin-api-security.md). Existing administrative clients must add
the `Authorization: Bearer TOKEN` header. Logging-level and payment-processing mutations, and the
admin miner-settings mutation, now use `PUT` rather than `GET` or `POST`; force-GC remains `POST`.
Read-only administrative `GET` routes also require authentication. The former public
`POST /api/pools/{poolId}/miners/{address}/settings` endpoint has been removed because knowledge of a
recent mining IP address was not adequate authorization. This is a breaking but necessary security
change for admin scripts and front ends.

Two read-only responses also become stricter. An administrative balance lookup for an unknown pool
now returns `404 Not Found` instead of a misleading zero balance, and the public `/api/help`
catalogue no longer lists administrative routes. Update scripts that depended on either legacy
behaviour before deploying.

### Security: administrative API whitelist enforcement

This release fixes an administrative API whitelist bypass that affected shared public/API
listeners. ASP.NET Core routes paths case-insensitively, but the previous whitelist check compared
path prefixes case-sensitively. A differently cased path such as `/API/ADMIN/...` could therefore
reach an administrative controller without passing through the configured admin IP whitelist.
Protected-path matching is now case-insensitive and path-segment bounded. It also fails closed when
the remote address is unavailable and correctly treats IPv4-mapped IPv6 addresses as their IPv4
equivalent. Operators who keep `/api/admin` on the shared public listener should treat this as a
security fix and update promptly.

Administrative routes remain subject to the public API rate limiter before the admin IP whitelist
and bearer token are evaluated. This preserves abuse control and bounds rejection-log amplification
from unauthorized sources. Loopback is exempt by default; trusted remote automation that requires
an exemption must add its narrowly scoped source address to `api.rateLimiting.ipWhitelist` as well
as `api.adminIpWhitelist`. The rate-limit IP whitelist bypasses API throttling globally, not only
for administrative requests, so restrict its entries to trusted fixed addresses.

### Security hardening: bounded protected-route rejection logging

Source-IP whitelist rejection logs for `/api/admin` and `/metrics` are now bounded against log
amplification. Each route family owns an independent, fixed-size limiter: its first rejection is
written at `Info`, intervening rejections are counted, and the next informational entry after the
one-minute monotonic interval includes the suppressed count. Per-request details remain available
at `Debug`; enabling that level during hostile traffic can substantially increase log volume.

A summary remains pending until another rejection arrives after the interval, and the source shown
on it belongs to that current request rather than the potentially different suppressed sources.
Varying attacker addresses does not increase limiter state, and a metrics flood cannot suppress
the first administrative rejection. Bearer-authentication rejection logging retains its separate
per-pipeline limiter.

New Prometheus counter `miningcore_api_ip_whitelist_rejections_total`
increments for every whitelist rejection regardless of log suppression. Its `route_family` label
is restricted to the fixed values `admin`, `metrics` or `other` and never contains a source address
or request path, preserving bounded metric cardinality under hostile traffic.

Authorization behavior is unchanged. Every client outside the applicable whitelist still receives
`403 Forbidden`, including when `api.rateLimiting.disabled` is `true`. Exact supported `/metrics`
scrapes continue to bypass the public API rate limiter, but rejected scrapes can no longer flood
normal informational logs. This is log-volume containment rather than request throttling; retain
dedicated listeners, narrow source whitelists, TLS where required and host/network firewall rules.

### Security hardening: protected browser resources and metrics methods

API-pipeline responses for the administrative and Prometheus route families now send
`Cross-Origin-Resource-Policy: same-origin`, `Cache-Control: no-store` and
`X-Content-Type-Options: nosniff` on success and on wrong-listener, rate-limit, whitelist,
authentication, credential-unavailable and method rejections. Protocol errors rejected by Kestrel
before a request enters the pipeline cannot carry these application headers. The resource policy
blocks eligible cross-origin no-CORS subresource use, but does not generally prohibit navigation or
iframe embedding. These headers do not prevent requests from being sent and are not a replacement
for listener isolation, IP whitelists, admin bearer authentication, TLS or firewall policy.

After existing listener, rate-limit and IP-whitelist controls accept a request, the `/metrics` route
family now accepts only the exact, case-sensitive `GET` and `HEAD` method tokens. `HEAD` returns the
normal exposition headers without a body, but still performs the full registry collection and
serialization server-side. It is not a cheaper high-frequency liveness probe. `OPTIONS`, `POST`,
lowercase lookalikes such as `get`, and every other method return an empty `405 Method Not Allowed`
response with `Allow: GET, HEAD` without invoking the exporter. Rejected listener and client
identities keep their existing `404`, `429` or
`403` response. Exact scrapes bypass the public API rate limiter, while rejected lowercase,
mixed-case and unsupported method tokens remain throttled. Ordinary Prometheus scrapes and
command-line `GET` clients require no change.
Custom health checks that incorrectly use another method must switch to `GET` or `HEAD`.

### Security hardening: metrics CORS isolation

The Prometheus `/metrics` route family no longer receives the public API's permissive CORS headers.
This applies case-insensitively on both dedicated metrics listeners and legacy shared listeners;
segment-bounded matching leaves public lookalikes such as `/metrics-export` unchanged. Public REST
and WebSocket routes retain their existing CORS behavior, while `/api/admin` remains restricted.

Prometheus, `curl` and other non-browser scrapers require no changes because CORS is a browser
control. A custom browser dashboard that directly scraped `/metrics` from another origin must move
that access behind a deliberately secured same-origin telemetry service. Listener isolation,
`metricsIpWhitelist`, TLS and firewall behavior are unchanged.

### Dedicated admin and metrics listeners

`api.adminPort` and `api.metricsPort` now create real, route-isolated listeners. When configured,
`/api/admin` and `/metrics` are no longer served on the public `api.port`; public REST and WebSocket
routes are not served on either dedicated port. The existing IP whitelists continue to apply.

Before upgrading a configuration that sets these ports:

1. Permit the required trusted sources to reach the dedicated ports through the firewall.
2. Point Prometheus at `http://127.0.0.1:4002/metrics` or the configured equivalent. For the
   standard ports, change `http://127.0.0.1:4000/metrics` to `http://127.0.0.1:4002/metrics`.
3. Keep reverse proxies and public clients on `api.port` only.
4. Publish the extra ports explicitly for a container deployment.
5. Verify firewall, container and reverse-proxy mappings before restarting, then confirm protected
   routes return 404 on the public port.

`api.port` defaults to `4000` when omitted. Omitting either optional port keeps that route on the
public listener for backwards compatibility. If `adminPort` is omitted, explicitly deny
`/api/admin` at the reverse proxy unless the admin whitelist and firewall are the intended
protection. If `metricsPort` is omitted, likewise deny `/metrics` unless public metric exposure is
intentional. A same-host reverse proxy normally reaches Miningcore from trusted loopback, so the
application whitelist alone does not block a route forwarded by that proxy.

Explicit API ports must
be unique and in the range 1–65535. Enabled internal Stratum ports must also be in that range;
port `0` is now rejected instead of creating an unpredictable ephemeral mining endpoint.
TLS-enabled deployments use the same configured certificate on every listener. An API listener
that uses the same port and an overlapping bind address as an enabled local Stratum endpoint now
stops startup with the conflicting port identified; different specific bind addresses may reuse a
port.

Enabled Stratum endpoints follow the same address-aware rule: two pools may share a numeric
port on distinct specific IPv4 or IPv6 addresses, while identical addresses, wildcards and
IPv4-mapped equivalents fail startup with both pool and endpoint identities. All overlapping pairs
are reported together so operators can correct the complete configuration before restart. See
[API listener isolation](configuration.md#api-listener-isolation).

Every enabled internal Stratum port must map to an endpoint object. A JSON `null` endpoint now
stops normal startup with the affected pool and numeric port identified instead of being treated as
an omitted loopback address. Disabled and relay-only pools retain deferred listener validation, and
`-rs` recovery continues to discard listener settings because it opens no Stratum sockets.

An enabled relay-only pool remains available through the public API, but unusable null endpoint
entries are omitted from its public `ports` map instead of causing the complete pool response to
fail. Miningcore warns at startup when an enabled relay-only pool retains such an entry. API reads
now project listener settings into dedicated public endpoint DTOs rather than mapping or mutating
the live configuration type. The public DTOs have no TLS credential fields or trusted
PROXY-protocol peer allow-list, preventing those runtime-only values from entering the response
even when legacy null serialization is enabled.

Consequently, `ports[*].tlsPfxFile` and `ports[*].tlsPfxPassword` change from `null` to absent.
`ports[*].tcpProxyProtocol.proxyAddresses` was previously returned with the configured trusted-proxy
allow-list and is now absent entirely. This is an intentional information-disclosure hardening change.
REST clients must remove references to those private fields; the remaining endpoint keys retain their
existing names and values.

Consumers compiling directly against Miningcore response classes must also update the generic value
type of `PoolInfo.Ports` from `PoolEndpoint` to `ApiPoolEndpoint`.

Normal startup now requires a non-null `paymentProcessing` object in every configured pool entry,
including disabled pools. Keep the object and set its `enabled` value to `false` when payouts must
remain disabled. An omitted object or explicit JSON `null` now stops startup with the affected pool
identified, rather than allowing a later API or payout path to fail with a null reference. The
`-rs` share-recovery command continues to discard this live-service setting and can import durable
shares from a damaged configuration. As a defensive response boundary, an invalid programmatic
pool with no payment configuration omits `paymentProcessing` from `/api/pools` and
`/api/pools/{id}` instead of fabricating disabled or zero-valued payout defaults.

`PoolInfo.ShareBasedBanning` now uses the dedicated
`ApiPoolShareBasedBanningConfig` response type instead of exposing
`PoolShareBasedBanningConfig` directly. This is a source- and binary-level .NET API type change for
consumers that reference Miningcore assemblies; those consumers must update the property type and
rebuild. The JSON contract on `/api/pools` and `/api/pools/{id}` is unchanged: `enabled`,
`checkThreshold`, `invalidPercent`, `time`,
`minerEffortPercent` and `minerEffortTime` retain their names, values and existing null behavior.
The separation is preventative API-contract hardening rather than remediation of a known leak.

Public pool-response redaction now removes every case-insensitive duplicate of known blockchain
wallet-password and wallet-private-key settings from the untyped `paymentProcessing` extension-data
bag. Earlier builds could return one live credential through `/api/pools` and `/api/pools/{id}` when
the configuration contained the same sensitive setting more than once with case-variant names, such
as both `WalletPassword` and `walletPassword`. The affected redaction paths are Alephium, Bitcoin,
Ergo, Handshake and Kaspa wallet passwords plus Warthog wallet private keys.

Operators can assess exposure by inspecting their configuration locally for duplicate sensitive
names after ignoring case.
If checking `/api/pools`, use a trusted local connection, avoid saving or sharing the response and
treat any key under `paymentProcessing.extra` matching `walletPassword` or `walletPrivateKey`
without regard to letter case as exposed. Operators who used such a configuration should upgrade,
remove the duplicate entries and rotate every wallet password or private key that may have appeared
in a public response. Treat reverse-proxy, client and monitoring logs containing those responses as
sensitive until their retention period has expired or they have been securely removed.

`paymentProcessing.extra` is now a typed, family-aware public projection instead of an untyped
copy-and-redact dictionary. The REST response remains nested and preserves the configured spelling,
JSON scalar type, value and explicit-null presence of approved fields, including coercible legacy
representations. Unknown settings, malformed or non-scalar values, case-ambiguous duplicates and
wallet credentials are omitted. This also closes a pre-existing
disclosure path for Bitcoin wallet-password settings reused by Equihash, Nexa, ProgPoW and
SatoshiCash, whose family names were outside the former redaction switch. Operators using those
families should inspect trusted local copies of prior `/api/pools` or `/api/pools/{id}` responses
and related proxy, client or monitoring logs for any key matching `walletPassword` without regard
to case; if found, rotate that wallet password and handle retained responses as sensitive data.

The REST names and normal/legacy null behavior of approved non-sensitive fields are preserved.
JSON object member order is not a public contract and may differ from configuration order. Unknown
extension fields are intentionally no longer returned. Direct .NET consumers must change
`ApiPoolPaymentProcessingConfig.Extra` from `IDictionary<string, object>` to
`ApiPoolPaymentProcessingExtra` and rebuild. External Newtonsoft re-serialization no longer
flattens entries; it emits the typed `Extra` property as a nested object using the consumer's
contract resolver (`extra` with a camel-case resolver). See
[the public API contract](api.md#pool-response-contracts) for the complete allow-list.

REST consumers must continue accepting runtime-coercible legacy scalar representations rather than
inferring the JSON type from the new .NET property type.

Normal startup now reports unrecognised or malformed `paymentProcessing.extra` entries for enabled
pools that are omitted from the typed public response. The one-time, family-aware diagnostics use
the same public projection and runtime-binder contract, so recognised runtime-only wallet
credentials remain silent rather than being mislabelled as unknown. Actionable warnings distinguish
unknown keys, ambiguous case variants, unsupported public scalars and conversion failures. They
never log values, replace every sensitive-looking omitted key name with
`<redacted-sensitive-key>`, escape unsafe characters in ordinary names within a fixed output-length
bound and emit at most ten key warnings per pool plus one reason-grouped remainder summary. A
redacted unknown-key warning can list the family's recognised private field names as safe spelling
hints without echoing the supplied name.

Disabled pools, share recovery and API requests do not emit these warnings. They use the dedicated
`PaymentExtraDiagnostics` NLog category for independent
routing or filtering through the standard console and main log. Per-pool files remain limited to
their pool-id logger. A private entry can still be active runtime configuration when the coin
family's binder accepts it; operators should correct or remove a warning-producing setting only
after checking that family-specific contract.

Cluster and coin-template configuration loading no longer allows Json.NET to interpret full
ISO-looking date-time strings as dates. UTC, offset and unsuffixed date-time values now survive
normal startup, recovery-mode configuration loading, typed payment-extension projection,
parsed-configuration output and approved REST responses. Date-only strings were already preserved
and remain covered by regression tests. This intentionally corrects earlier builds that could
replace configured text with a normalized, culture-dependent date representation.

It affects
extension values such as Handshake `walletName` or `walletAccount`, Kaspa
`versionEnablingMaxFee`, custom
coin-template extension values, and any other configured string that resembles a full date-time.
System.Text.Json and Newtonsoft deserialization of the public payment DTO from JSON text now
preserve the same typed string value. Newtonsoft clients that first materialize a `JObject` must use
`DateParseHandling.None`; the DTO rejects an already-coerced `JTokenType.Date` because its exact
lexical value can no longer be recovered.

Operators or API clients that relied on the normalized
value must instead configure the literal they require and update that dependency before upgrading.
RPC, Stratum, recovery-journal and schema-file readers retain their existing parsing behavior.

Enabled internal Stratum sockets are now pre-bound and retained as one all-or-nothing cluster
startup phase. A non-local address, occupied endpoint, invalid IPv6 scope or other bind failure stops
startup before any pool is announced online and releases all sockets already acquired by that
attempt. The failure identifies the pool, effective endpoint and operating-system socket error.
Broadcast and multicast listener addresses are rejected during configuration validation, while
IPv4 loopback and link-local ranges remain eligible for the authoritative host bind. Existing valid
listener configurations require no migration.

Reserved sockets remain bound but do not call
`Listen` until their pool finishes initialization; activation must succeed before the pool announces
`Online`. Reserved listeners are exclusive rather than `SO_REUSEADDR`-enabled, and all server-
initiated accepted-socket closes—including ordinary host shutdown, malformed requests, TLS handshake
failures, request-handler faults and independent send-timeout cancellation—use abortive cleanup.
Accepted sockets are protected against
unclean process termination by default, while only genuine peer-initiated EOF switches to graceful
close. This permits bytes already written to the network to drain but does not drain Miningcore's
application send queue during shutdown.

Startup retries `AddressAlreadyInUse` with one cluster-wide
bounded retry-delay budget totalling up to 90 seconds when residual `TIME_WAIT` survives an unclean
stop; scheduled waits do not multiply with the number of endpoints. Bind-call duration and scheduler
overshoot remain outside that delay budget, so it is not a hard wall-clock deadline.
Active-interface masks are used
only to reject known subnet-directed IPv4 broadcast identities; ordinary addresses still use bind as
the host-specific source of truth.

This lifecycle intentionally changes the source-level extension surface: the protected
`StratumServer.RunAsync(CancellationToken, StratumEndpoint[])` and `PoolBase.RunStratum` helpers are
no longer available to out-of-tree subclasses. Custom pool implementations must use the base
`PoolBase.RunAsync` lifecycle so they cannot bypass cluster-scoped reservation, activation-before-
online ordering or retained-socket cleanup. Miningcore does not provide a compatibility helper that
would silently restore the unsafe per-pool bind path. The protected surface now also provides
`CreateConnectionId` and `BeforeConnectionTaskRemovalAsync` lifecycle hooks, while
`UnregisterConnection` fails fast when the identity is absent instead of relying on a Debug-only
assertion. Out-of-tree subclasses must not call it defensively for an already-removed connection.

After a terminal completion or error callback has been invoked, an exception from that callback or
subsequent stream teardown is logged and absorbed: `DispatchAsync` completes without issuing a
second terminal callback. Operators diagnosing lifecycle-callback programming errors must therefore
inspect the connection error logs rather than expecting a faulted dispatch task.
The native resolver contains an explicit FreeBSD libc fallback, but FreeBSD is not runtime-tested in
CI and is not promoted to a first-class supported Miningcore deployment target by this change.

Listener-only validation is skipped during `-rs` share recovery because that mode opens no API or
Stratum sockets. Recovery stream-rebuilds the top-level configuration from `logging`, `persistence`,
`pools`, `shareRecoveryFile`, `shareRecoveryStateDirectory` and optional `coinTemplates`. Malformed
or duplicate live-only API, statistics, relay, banning, notification, NiceHash, memory,
mining-concurrency and cluster-identity settings therefore cannot block a durable-share import or
recovery-state command. Strict duplicate, schema and CLR validation remains for the settings the
recovery command consumes. After ambiguity checks, each pool is similarly rebuilt from its required
ID plus optional string coin metadata, so stale listener, wallet, daemon, payout, banning, recipient,
timing and extension fields are excluded from the recovery boundary.

Recovery logging is now narrowed to the console level and colour settings consumed by the one-shot
command. Stale file-only logging values cannot block import, and an absent, null or wholly malformed
logging section receives a default informational, non-coloured console logger so recovery progress
remains visible. Invalid but correctly typed log-level names now fail during configuration
validation with the accepted NLog names listed, rather than surfacing later during logger setup.
Committed-journal retirement now remains resumable if a historical pool ID is removed from the
configuration after the database commit. The resume path still proves the PostgreSQL manifest,
record count and content hash before destructive retirement and never replays the committed data.
That committed cleanup also no longer depends on the current AuxPoW indexes; fresh or unproven
imports still require them before their transaction begins.

Recovery also sanitizes optional `coinTemplates` metadata before schema validation. Valid custom
template paths are retained, while non-string entries or a malformed non-array value cannot block
share import, verification or acknowledgement. Normal startup continues to reject those values.

Share import now validates the configuration boundary it actually consumes. `-rs` accepts an
all-disabled pool set and returns from preflight before mining, hashing or native solver
initialization. Pool IDs and complete PostgreSQL persistence remain mandatory. Recovery partition
preflight checks every configured pool ID, and those IDs form an explicit journal allowlist: an
unknown or mistyped record ID fails before a pending marker, transaction or manifest registration.
Validated journal records that use merged-mining block persistence trigger the AuxPoW
idempotency-index preflight before the import transaction begins.
Best-effort template loading now includes disabled pools so recovered block notifications retain coin
metadata when available; missing paths, missing metadata or undefined coins warn and continue.
Normal startup remains unchanged and strict.

The regenerated configuration schema also corrects previously omitted boolean fields
(`banning.banOnLoginFailure`, `logging.gpdrCompliant`, `pools[].enableAsicBoost` and
`persistence.postgres.enableLegacyTimestamps`) and requires non-null strings in `coinTemplates` and
all address-whitelist arrays.

### Auxiliary-template RPC observability

Litecoin-Dogecoin merged mining now distinguishes a configured `createauxblock` timeout from host
or shutdown cancellation. Timeout logs name the configured deadline instead of reporting the
generic `Cancelled` transport text. Failed, timed-out and cancelled attempts are included in a new
seconds-based auxiliary RPC histogram with bounded phase and outcome labels. Its `_count` series is
the attempt counter. Separate metrics report entries into degraded cached-template operation,
whether a usable merged-mining job is installed and whether the parent pool is currently using
cached auxiliary data. Every series identifies both the Litecoin parent and Dogecoin auxiliary
pool. RPC series also separate ten-second startup
synchronization from recurring template refreshes, so two parents that share one auxiliary pool
cannot overwrite each other's state or combine different timeout policies.
The histogram has ten bounded label sets per configured parent/auxiliary pair (two phases by five
outcomes); each label set exports the configured buckets plus `+Inf`, `_sum` and `_count`.

Miningcore continues Litecoin mining with the last valid Dogecoin template during a temporary
auxiliary refresh failure. A successful refresh clears the degraded gauge only after its template
is installed in a merged-mining job, or when it reconfirms the auxiliary identity already installed.
Availability remains zero between daemon synchronization and installation of the first usable
merged-mining job, even when the daemon returned a parseable template. Deadline enforcement is now
deterministic: a response that arrives after timeout or shutdown already won is discarded rather
than allowed to override that result. This can expose a narrow increase in entries into degraded
cached-template operation at the configured deadline boundary. Review the troubleshooting guidance
before changing `auxiliaryTemplatePollTimeoutMs`, because a longer deadline can delay a fresh parent
job.

### Logging and disk recovery

Miningcore now rotates every configured NLog file natively before a write would grow it beyond
512 MiB and retains four archives per file target. Remove legacy Miningcore `logrotate` rules that
use `copytruncate`; combining both mechanisms can create sparse files, while restarting the service
from `postrotate` disconnects miners. See
[Log files and rotation](configuration.md#log-files-and-rotation) for capacity planning.

The database guide now includes a guarded [disk-exhaustion recovery runbook](database.md#recover-after-disk-exhaustion).
It restores storage, PostgreSQL and coin daemons in dependency order before Miningcore and links to
the existing payout-ownership reconciliation procedure for an unclean database-session loss.

#### Recovery journal integrity

Recovery-journal appends now roll back a partial write to the previous file length, force-flush the
rollback, and refuse to extend an incomplete line or framed batch. First creation uses a
force-flushed temporary file, atomic rename and Linux parent-directory synchronisation.

The framed journal adds the following integrity checks:

- A first-byte format marker and chained v2 batch trailers record the sequence, previous frame,
  expected count, record SHA-256 and deterministic frame digest.
- Miningcore streams and verifies the chain at startup, on first fallback entry and before import.
- Later appends verify the cached file identity and length, then hash only the new frame.
- Every forced append commits an independent terminal sequence/digest anchor, detecting removal of a
  complete final frame.
- Readers limit individual recovery lines to 1,048,576 characters and normalise frame-content line
  endings to `\n`.

The independent anchor protects newly committed terminal frames. Incident checksums remain necessary
for legacy history.

#### Queue overflow and graceful shutdown

A bounded persistence queue transfers overflow to one bounded emergency journal writer outside the
mining admission lock. It does not accept unlimited memory or blocked-caller backlogs. The emergency
writer drains up to 250 shares into one force-flushed chained frame and anchor update; each affected
Stratum response waits for its containing batch.

Graceful stop drains acknowledged shares independently of hosted-service cancellation. It allows up
to 20 seconds for PostgreSQL, reserves 15 seconds for transaction recovery and fatal handling, then
uses the remaining service-manager window to journal the unresolved registry. The supplied systemd
unit has a 90-second stop timeout.

#### Fatal accounting failure

If PostgreSQL and the recovery journal both fail, Miningcore closes a coordinated share-acceptance
boundary. It stops new admissions, drains earlier publication and response admissions, captures the
quiescent unresolved registry, and cancels queued responses. Miningcore then:

1. Writes a persistent, hashed fatal latch in an independent service-owned state directory.
2. Attempts a bounded critical administrative notification.
3. Exits with dedicated status 74 instead of continuing without durable accounting.

Candidate persistence uses the same mandatory latch and direct alert path. The supplied systemd unit
does not restart status 74, and every normal startup—including relay nodes—remains blocked until the
incident is reconciled and acknowledged. A later dual-target candidate loss upgrades an earlier
general shutdown to status 74 and records a distinct incident.

The fixed latch is force-flushed in a hash-pending state before exact shares are streamed once into
an incrementally hashed sidecar. Serialization and incomplete-sidecar failures therefore still block
restart. The read-only `--verify-share-recovery-state` command validates incident metadata, sidecar
hashes and bounded records without modifying evidence. Memory exhaustion stops verification rather
than attempting to continue.

State-directory uncertainty also fails closed with status 74. Miningcore accepts missing terminal or
import state only after exact directory enumeration; directories, symbolic links, unsupported
entries, malformed content and inaccessible state are rejected.

#### Recovery path ownership and filesystem safety

Configure `shareRecoveryFile` as an absolute path on separately monitored or reserved storage where
possible. The database runbook explains evidence preservation and manifested import verification.

Local recording, merged-mining relay submission and recovery import acquire the same adjacent,
process-lifetime ownership lock before inspecting state and retain it through final shutdown
journalling. Its identity does not depend on `shareRecoveryStateDirectory`. Linux uses a native
exclusive lock; Windows retains an exclusive handle. A second process using the same recovery path
fails before pools start, regardless of its Stratum configuration.

Miningcore retains the physical parent directory for journal creation, append, validation, import
and retirement. A stable parent symlink is supported, but later replacement or retargeting fails
closed. Journal and owner-file symlinks, hard links and non-regular objects are rejected without
blocking on FIFOs. The acknowledgement command acquires the same native owner before changing fatal
evidence.

On supported Ubuntu Linux hosts, no-replacement publication uses
`renameat2(..., RENAME_NOREPLACE)` plus retained-directory `fsync`. Unsupported libc, kernel or
filesystem responses use a no-replace `linkat`/`unlinkat` fallback. A crash between those calls can
leave two names for one inode; single-link checks reject that state. Filesystems supporting neither
method are unsupported rather than allowed to replace evidence.

Windows pins the physical directory and uses write-through child handles, but does not claim an
equivalent explicit directory-metadata `fsync`. A hostile parent retarget can leave forensic files in
the retained directory after an operation fails closed; preserve and reconcile them rather than
deleting them as routine cleanup.

#### Interrupted recovery import

Recovery import uses a durable, multi-phase source-retirement marker. Startup and journal appends
stay blocked until Miningcore has:

1. Revalidated the source chain, anchor, semantic hash, record count and file identity.
2. Renamed and synchronised the committed source archive.
3. Recorded archive durability and anchor-retirement authorisation.
4. Retired the anchor while retaining its validated terminal sequence and digest.

Rerunning the same recovery command resumes this sequence without changing the manifest identity or
replaying records. Miningcore rechecks the same non-writable file after rename, rejects aliases of
the configured source, and validates the retained directory and marker at destructive boundaries.
Do not import overlapping reviewed files: manifests identify whole sources, not individual shares.

Prometheus now exports current depth, process-lifetime high-water mark and configured capacity for
both the primary share-persistence queue and emergency recovery-journal queue. The fixed `queue`
labels are `primary` and `emergency_journal`; operators can alert on saturation trends before the
emergency path or fail-stop boundary is reached. Admission and removal use exact serialized
occupancy accounting under concurrent producers, and an overflow counter records every rejected
write. Relay-only nodes omit these local-recorder series instead of reporting nonexistent queues as
healthy and empty.

Fatal incident completion is resumable across the durable boundary between publishing a completed
incident/sidecar and replacing its earlier hash-pending latch. Verification reports that exact state
as recoverable but still startup-blocking; startup or acknowledgement revalidates the immutable
fields, initial-latch digest, complete sidecar and chain tip under the mutation lock before publishing
the completed latch. Any mismatch remains startup-blocking evidence.

#### PostgreSQL transaction outcome safety

Unexpected mapper, connection, transaction or repository failures now quiesce mining, force-flush
the unresolved registry to the recovery journal and stop with a general failure. If the journal also
fails, status 74 and the fatal latch remain authoritative.

The share-persistence PostgreSQL transaction lifecycle is cancellation-aware and bounded through
open, begin, repository commands, commit, rollback and cleanup. Transaction and connection disposal
run as one ordered background sequence under a four-second aggregate wait because ADO.NET disposal
does not accept cancellation. Other API, statistics and payout `RunTx` callers retain synchronous,
ordered disposal.

If transaction disposal consumes the bound, connection disposal waits for it. Cleanup that finishes
later logs its outcome, resource stage and elapsed time. Once the commit outcome is known, cleanup
can add evidence but cannot change that classification:

- Cleanup failure after a known commit removes that batch from replayable state.
- Cleanup failure while commit is uncertain remains secondary evidence.
- A PostgreSQL error with a SQLSTATE proves that `COMMIT` was rejected and the batch is replayable.
- Transport errors, timeouts, cancellation after commit entry and unknown provider failures remain
  outcome-uncertain.

An unproven commit is never copied into the importable journal. Its exact share JSON is written to
the sidecar referenced by the status-74 latch for manual reconciliation.

Active Stratum dispatch tasks and in-flight requests receive a five-second bounded drain before
Share Recorder intake closes. If that expires, Miningcore closes admission and returns a non-zero
stop without consuming the recorder's reserved shutdown window.

#### Incident evidence and acknowledgement

Fatal, terminal and import state subdirectories are parent-synchronised on first creation. State and
alias inspection uses atomic, no-follow regular-file handles on Linux and Windows.

Fatal incidents form a sequence and previous-digest chain anchored by the fixed latch's tip and
expected count. The first v3 incident also anchors retained legacy-v2 incidents. After database
reconciliation, `--acknowledge-share-recovery-state` re-verifies all evidence, publishes an immutable
`.acknowledged` anchor, and removes only the active latch.

Manual latch deletion does not unblock startup. Acknowledgement resumes safely after interruption,
later incidents extend the acknowledged tip, and changed or missing evidence fails closed. Metadata
verification enforces strict UTF-8, a 64-KiB total raw-byte limit, bounded lines and stable path and
handle identity. Every startup rechecks acknowledged sidecars, hashes and record counts. Prerelease
v2-only incident sets can be preserved with a v4 legacy-set anchor.

A persistent, path-scoped mutation lock serializes startup inspection, fatal publication and
acknowledgement across processes. Before destructive source rename or anchor removal, recovery import
also re-confirms the exact PostgreSQL manifest through a fresh connection.

These local-recorder guarantees do not turn `shareRelay` into an acknowledged transport. A relay
sender's positive response proves only local in-memory relay-queue admission, not remote receipt or
PostgreSQL persistence. Also, up to the normal 65,536-share local recorder queue remains volatile
during abrupt process or machine loss; the bound limits exposure but does not provide power-loss
durability.

### Payout and WebSocket compatibility

This release changes Bitcoin-family payout accounting from rounding to truncation at the configured
`payoutDecimalPlaces`. The truncated wallet request is now also the payment-history amount and miner
balance deduction; any residual remains on the balance for a later payout. Review the
[configuration guidance](configuration.md#bitcoin-family-payout-precision), particularly when a
template relies on the four-decimal fallback.

Only positive-percentage `rewardRecipients` are omitted from public payment history. A configured
zero-percent recipient is inactive: if that address also mines, its ordinary payout remains visible
in the `payments` table and API. This makes the zero-percent examples behaviorally inert while
preserving the established privacy treatment for active pool-fee and donation recipients.

Before enabling Bitcoin-family payments, confirm whether the pool or miners pay transaction fees.
Pool-paid fees require a confirmed spendable reserve because a matured coinbase may cover the
recipient outputs but not the additional fee, causing `sendmany` to return `Insufficient funds`
code `-6`. Normal `sendmany` requests can deduct fees from recipients when `minersPayTxFees` is
enabled, but per-recipient fallback submissions can still require additional spendable input. Follow the
[wallet-readiness and backup runbook](operations.md#bitcoin-family-payout-wallets); do not repair
balances or issue a replacement payment manually. A complete Dogecoin mainnet cycle on RC.8,
including this conclusive failure and scheduled recovery after funding, is recorded in the
[mainnet validation record](mainnet-validation.md#rc8-dogecoin-merged-mining-payout).

The public WebSocket `payment` event is also revised. It adds `outcome`, `submittedAmount`,
`precisionAdjustment` and safe accepted/failed/uncertain/not-attempted aggregate counts and amounts.
It no longer exposes `error` or recipient-level reconciliation because those fields can reveal wallet
errors, addresses and transaction mappings. Update front ends that consumed the old `error` field
before deploying this release; see the [payment event contract](api.md#payment-event-contract).

Uncertain payout notification ownership and partial-batch reconciliation now apply across supported
coin families, including paged and per-recipient wallet APIs. Known persisted, rejected, in-flight
and untouched recipients remain distinct when a later submission becomes uncertain. Administrative
amounts use exact invariant decimal formatting with insignificant trailing zeroes removed, and
duplicate transaction IDs returned by separate per-recipient submissions fail closed.

Kaspa multi-transaction payouts additionally require a complete ordered identity set, persist the
final recipient-facing transaction as canonical, and retain every prerequisite ID for notification
and reconciliation. Kaspa success events preserve the existing flat `txIds` list and add an optional
`recipientTransactionChains` mapping with each recipient address, canonical ID and ordered chain.
Equihash and Handshake payout wallets unlocked by Miningcore are relocked in bounded cleanup even
when payout processing fails or the host is shutting down. Handshake persists a returned transaction
before relock cleanup; relock errors raise a separate administrative alert without replacing the
financial outcome. Handshake now requires successful wallet discovery or selection before `sendmany`.

Handshake and Equihash treat cancellation during `walletpassphrase` as ordinary pre-submission
shutdown and conservatively attempt bounded relock when the unlock result is unknown.

### Example configuration baselines

The packaged catalogue includes standalone Bitcoin Cash and combined Bitcoin/Bitcoin Cash SOLO
examples. Bitcoin Cash uses the bundled `bitcoin-cash` template, `BCash` address decoding and
mainnet P2PKH CashAddr wallet fields. P2SH CashAddr values are not supported by the current payout
path. The same-host combined topology keeps Bitcoin Core on its mainnet defaults and requires a
separate BCH data directory plus these Bitcoin Cash Node settings. The BCHN service must select it
with `-datadir=/var/lib/bitcoin-cash` (or use an equivalently isolated `-conf` path) before reading
the node configuration:

```ini
datadir=/var/lib/bitcoin-cash
rpcport=8432
port=8433
listenonion=0
```

This also prevents BCHN's automatic onion listener from competing for loopback port `8334`;
operators that need a BCH onion service must configure a separate non-conflicting onion bind and
Tor target.

The exact `getblocktemplate` request emitted by Miningcore, including `rules: ["segwit"]`, was
accepted during a smoke test against the official x86-64 Bitcoin Cash Node v29.1.0 release. The BCH
examples therefore do not need a `gbtArgs` override for that supported daemon version.

Every example that exposes internal Stratum now has named low- and high-difficulty tiers with
VarDiff. Receiver-only share recorders and auxiliary-only pools remain single dormant endpoint
descriptions because they do not accept miners. Active examples explicitly record their listener
mode, polling and rebroadcast behavior, reviewed inactive-client timeout, explicit 30-second
idle-VarDiff sweep, payout threshold and payout scheme. The difficulty values use a consistent
relative spread on existing per-family scales; they are commissioning baselines rather than an
audit of every miner model. CI requires exactly one positive, distinct low/high pair, permits the
low tier to retarget below its starting value and pins the 15-second target, 90-second retarget and
30% variance baseline. `maxDelta`, where configured, remains an absolute difficulty-step cap.

The Dash ZMQ-only example now places `zmqBlockNotifySocket` and its topic on the daemon endpoint read
by the Bitcoin-family job manager. Its zero `blockRefreshInterval` therefore means genuine
notification-only template updates instead of silently discarding the configured socket.

Example CI now derives exact-casing pool, daemon and payment extension contracts from each coin
family's runtime types. Unknown, mis-cased, wrong-family, wrong-scope and wrong-typed values fail the
suite. This closes the class of fixture error in which a misplaced or ineffective extension remains
structurally valid but is ignored after extension-data binding.

Bitcoin-derived configuration now represents the established runtime scopes explicitly:
pool-level `minimumConfirmations` controls payout reconciliation, while daemon-level
`zmqBlockNotifySocket` and `zmqBlockNotifyTopic` control template notifications. The previous public
`BitcoinDaemonEndpointConfigExtra` aggregate remains available for external .NET compatibility, but
Miningcore binds the two runtime paths through scope-specific contracts.

`config.example.json` demonstrates inactive zero-percent reward-recipient placeholders instead of
empty arrays. These placeholders do not collect rewards and must be replaced or removed with every
other `CHANGE_ME` value before production.

### Coin definition accuracy

The bundled definitions now select StakeCubeCoin's current SCCPow implementation instead of a
later duplicate legacy X11 entry, and Zetacoin's hybrid PoW/PoS definition now uses its current
Scrypt proof-of-work algorithm. Duplicate JSON properties at any level within one coin-definition
file—including coin identifiers, nested hasher settings, and network parameters—are rejected at
startup instead of silently allowing the final value to override an earlier one. This is a
deliberate fail-closed compatibility change; explicit redefinitions across separately loaded files
remain supported.

The stale HelpTheHomeless X16R definition has been removed because the maintained chain uses X25X,
which is not included in the packaged native runtimes. Miningcore's historical non-working
DigiByte Odocrypt implementation was also removed at that boundary; `v0.3.0-rc.1` restores a
source-verified current-mainnet implementation under the new `digibyte-odocrypt` template described
in its highlights above. MeowCoin's existing MeowPow definition remains valid; its newer Scrypt
mode is AuxPoW-only and requires generalized
merged-mining support before it can be offered as a Miningcore template.

## Maintainer release procedure

This section is for repository maintainers. Operators installing or recovering a service should use
the task links at the top of this guide and the [troubleshooting guide](troubleshooting.md).

### Build and package contract

The release workflow accepts SemVer tags reachable from `dev`, for example `v0.4.0-rc.3` or
`v0.3.0`. It first builds and smoke-tests the Ubuntu 26.04-based source `Dockerfile`, then builds and
fully tests separate Ubuntu 26.04 primary and Ubuntu 22.04 compatibility archives. The Jammy archive
is built inside an Ubuntu 22.04 job container on a maintained hosted runner, so its publication does
not depend on GitHub retaining the retiring `ubuntu-22.04` runner image. Both release lanes use a
stable hosted runner and an immutable, digest-pinned Docker Official Image.

The guide, source builds, archive tools and publication use the same tag grammar.
Use `vMAJOR.MINOR.PATCH` with no leading zeros in the three core numbers. An
optional prerelease suffix follows [SemVer 2.0](https://semver.org/spec/v2.0.0.html):
dot-separated identifiers contain ASCII letters, digits or hyphens. A digits-only
identifier cannot have a leading zero (`-rc.0` is valid; `-rc.01` is not).
Hyphens within an identifier are allowed, including consecutive ones. Build metadata
(`+suffix`) is excluded because the version also names a container tag.

The workflow-declared
build-image reference is recorded in each archive's `BUILD-INFO` and checked against the shared
release-target contract during collection; the in-container `VERSION_ID` check independently
confirms the selected Ubuntu release. Each lane runs the complete PostgreSQL-backed and ZeroMQ test
suite, validates native runtime links, and checks that the binary reports the release version and
source commit.

The workflow then verifies the two-archive set, creates one checksum manifest, smoke-tests the
26.04 packaged image, and publishes both archives and the container with provenance. Publication
uses an explicit, recoverable sequence: an unpublished draft receives and verifies the archive set,
a version-scoped staging tag records the container digest, the draft records that digest in
`CONTAINER-IMAGE.json`, and only a verified, published GitHub Release permits the public version
tags and mutable aliases to move.

The published container intentionally follows the serviced .NET Resolute runtime tag so rebuilt
images receive upstream security fixes. BuildKit attaches maximum provenance and an SBOM to record
the resolved build materials without freezing that runtime tag indefinitely. A weekly workflow
compares the archive-build tags with their reviewed manifest-list digests and fails visibly when a
pin needs review; updating a pin still requires the complete release validation. That scheduled
monitor runs independently of lint tooling, while the always-running .NET pull-request workflow
enforces ShellCheck for the release scripts.

### Workflow dependency contract

External GitHub Actions and reusable workflows must use a full upstream commit SHA with a bare
same-line `# vX.Y.Z` release comment. Resolve the release with `git ls-remote --tags`, dereference
annotated tags to commits when necessary, and inspect the pinned `action.yml` runtime and inputs.
The version comment identifies the release; it does not replace verification of the SHA. Put
runtime or migration notes on separate lines so Dependabot can update the version comment.
If upstream publishes only major tags, do not invent a three-part release comment: first review
an explicit exception and extend the guard's contract/tests to represent that upstream accurately.
Local `./` actions are source-controlled; `docker://` actions must use a SHA-256 image digest.
`scripts/release/test-workflow-action-pins.py` checks workflow YAML and tracked composite-action
definitions in the .NET job, including reusable workflows and quoted references. It rejects
floating/short pins, missing version comments, duplicate keys and YAML aliases. It checks syntax,
not upstream provenance; release-to-SHA verification remains part of dependency review.
The checker requires a Git checkout with Git installed so tracked composite actions cannot be
silently omitted; extracted release trees receive a named error. Use spaces in YAML pin annotations.
`--self-test` uses synthetic fixtures only. The normal check separately validates the live Docker
publisher, reporting policy failures as `Invalid workflow contract` even when action pins are
invalid; malformed YAML, duplicate keys and aliases still block publisher inspection. The gate accepts
the simple event-name equality with optional expression delimiters, parentheses and whitespace;
action `push` inputs require expression delimiters. More complex gates require a contract review.
Secret detection covers both dot and bracket access, including workflow/job environment values.

All checkout steps disable persistent Git credentials. Public repository fetches remain anonymous;
release publication uses its existing explicitly supplied API tokens rather than checkout state.
Specifically, `Validate release tag` in `.github/workflows/release.yml` runs
`git fetch --no-tags origin dev` anonymously on tag builds. Before making this repository private,
provide narrowly scoped, ephemeral authentication for that fetch and validate a tag build; otherwise
it will fail authentication because checkout no longer retains Git credentials. Do not restore
persistent credentials to PR checkouts to accommodate a private release fetch.

GitHub Actions version updates run weekly as one Dependabot group, with `ci(actions):` titles.
Both Actions and NuGet omit `target-branch` and follow the default branch (currently `dev`), allowing
their configuration to apply to security updates too. NuGet keeps individual monthly version updates
with `chore(deps):` titles so application-dependency changes can be reviewed separately.
Security updates are advisory-driven and also require the repository security-update
setting. Removing a branch override does not enable that setting. SHA-based Actions do not receive
the same Dependabot alert coverage as semantic-version references, so maintainers must also track
upstream advisories and review urgent fixes without waiting for the weekly run. See GitHub's
[Dependabot options](https://docs.github.com/en/code-security/reference/supply-chain-security/dependabot-options-reference)
and [alert limitations](https://docs.github.com/en/code-security/concepts/supply-chain-security/dependabot-alerts#limitations).

This update deliberately retains Checkout v6.1.0 and setup-dotnet v5.4.0, the existing major lines
used by the tested workflows, while migrating retired Docker and MSBuild runtimes. Checkout v7
and setup-dotnet v6 introduce separate ESM/dependency migrations; Dependabot may propose those
major upgrades for independent review. There is no major-version ignore rule.

The Docker Hub publisher requires the repository variable `DOCKERHUB_REPOSITORY` to name an
owned `namespace/repository`, and `DOCKER_USER` / `DOCKER_PASSWORD` secrets with publication
access to that repository. There is no default destination: an unset or malformed repository
fails before login. Do not configure the upstream author's namespace unless you control it.
Use a separate repository such as `<your-namespace>/miningcore-release-qualification` for
authorized qualification; do not use production `latest` for qualification experiments. Pull requests
changing that workflow build with the same metadata/Buildx actions but cannot log in or push to
Docker Hub; only `workflow_dispatch` enables public publication. Published images include BuildKit
provenance and an SBOM, and the run summary records the immutable image digest. Both publishers
build their final candidate in a digest-pinned registry bound only to the runner's `127.0.0.1`.
The storage is ephemeral and inaccessible from outside that runner. The publication helper pulls
and inspects the private digest before its first public write. It rejects additional runtime
platforms and copies the complete verified index with Skopeo `--all --preserve-digests`, without
rebuilding or stripping attestations. Public destinations require verified TLS.
Docker Hub receives `latest` directly, with a final digest check; no public staging tag is created.
Rejected candidates are discarded with the private registry at job cleanup. This does not attest that Docker
Hub credentials or registry publication work during a PR build; those require an authorized
manual publication. GHCR release publication remains the canonical release path.
The Docker PR check covers its workflow, the Release workflow, Dockerfile, `.dockerignore`,
shared release scripts/tests and the registry lab validator. It remains path-filtered and must
not be required by branch protection. The publication and registry-test job summaries record
`skopeo --version` and the installed Ubuntu package versions, including `python3-yaml` where
used. These packages follow signed Ubuntu archive updates rather than fixed version pins.
Its Buildx
docker-container driver supports publication attestations; PR builds load and inspect a local
preview. The disposable [registry lab](../scripts/test-lab/README.md) runs automatically before
publication and in a mandatory Release CI job. It proves that rejected candidate manifests and
contaminated layers never reach its separate destination registry, and verifies successful
digest/attestation preservation without publishing to Docker Hub or GHCR.

GHCR's public version-scoped staging tag is created only after private inspection; it remains part
of the recoverable publication protocol. GHCR also pulls and inspects the recorded staged digest before making the GitHub
Release durable or promoting any release tags. Resumed publication re-runs the check against the
recorded digest. A failed pull, unsupported layer compression or forbidden artifact stops promotion;
the earlier preview check cannot substitute for this registry check.

Production publishing fails closed until the repository administrator records successful
qualification and sets `GHCR_PUBLICATION_QUALIFIED=true` (or, separately,
`DOCKERHUB_PUBLICATION_QUALIFIED=true`). Leave an unused registry disabled. These are operator
controls for the complete publication transaction: **the GHCR gate also blocks the binary
`.tar.gz` assets and the durable GitHub Release**, including resumed tagged publications.
Withdrawing GHCR qualification therefore stops archive-only releases too. CI can still build
and inspect archives as workflow artifacts; those artifacts are not published GitHub Releases.
This coupling preserves the existing archive/image recovery contract. These flags are operator
attestations, not automatic proof: retain the successful run, identity/permission review,
candidate and retrieved index digests, provenance/SBOM digests, and interruption/retry evidence
in the PR before enabling publication. Qualify a separate repository using the intended workflow
identity and permission model; do not use production tags for experiments. On qualification, verify registry authentication/access controls, confirm
the destination digest matches the inspected candidate, and retrieve both provenance and SBOM
from the destination. Disposable-registry tests do not qualify production registry permissions.
The content gate also scans allowed regular-file contents in every saved layer, image
configuration (including environment and labels), and registry attestation payloads before
uploading anything publicly. Gitleaks 8.30.1 is pinned by archive and executable SHA-256;
the CLI installs it under ignored `build/release-tools` when missing, and verifies it before
every scan. Provider-specific rules remain enabled. The generic heuristic uses explicit
credential-name assignments: commas and `>` inside compiler symbols are not assignments.
This replaces the upstream generic rule in `production-gitleaks.toml`; it does not exempt
binary files or image layers. Direct library callers must run `production-secrets.py --install` first. Scanner
errors, checksum failures, unsupported attestations and input-budget exhaustion reject the
candidate. Metadata is fetched only from the runner-private registry by digest, with redirects
and proxies disabled. Candidate ignore files/comments cannot suppress findings, and CI emits
no matching values. Synthetic allowed-file, binary/UTF-16, environment/label, provenance and
SBOM negatives exercise this boundary. This is pattern-based detection, not a proof that all
possible credentials, encrypted data or malware are absent; review build arguments and use
BuildKit secret mounts for build credentials. No raw scanner input/report is uploaded.

The checked Ubuntu GnuTLS library contains public cryptographic self-test keys, and libssh2
contains PEM parser marker strings. `production-public-fixtures.json` records their exact
OS paths, package versions, full library hashes and upstream source. Only those public
constants are masked in the scanner's temporary input after the entire library hash matches;
the shipped library is unchanged and all remaining bytes are scanned. GnuTLS constants also
require individual SHA-256 matches against the upstream self-test arrays. A changed library,
another path, an unknown key or an added credential is not exempt. Distro updates that change
these binaries require a new source/hash review; do not broadly exclude a library or rule.

The PostgreSQL 17 service containers deliberately retain serviced major tags for disposable
integration-test databases. They are outside the archive-build pin/monitor contract; test jobs
therefore exercise current PostgreSQL 17 maintenance releases rather than a reproducible database
image. The serviced .NET runtime tags likewise retain their documented policy.

### Image-pin monitor contract

Pin drift exits with status 1. A registry failure uses advisory status 69 only when its diagnostic
matches a known transient network, service or rate-limit condition. Missing tags and every
unclassified inspection failure use status 70 and fail closed. The checker inspects every target
before deciding its final status, so a transient failure on one target cannot hide confirmed drift
on another. An advisory workflow warning names only the image tags for which no drift decision could
be made. Authentication failures remain fatal unless the registry diagnostic independently
identifies rate limiting. Missing Docker, Buildx or `imagetools inspect`, and unparseable resolver
output, also use status 70 because the monitor itself needs repair.

In GitHub Actions, untrusted registry and proxy diagnostics are printed only while
workflow-command processing is suspended, preventing their contents from creating annotations or
changing runner state. Each safe header, its evidence and the subsequent advisory warning share
stdout with confirmed-drift and monitor-validation diagnostics, making multi-target execution order
deterministic. This ordering guarantee covers messages emitted by the scripts; Bash runtime warnings
bypass their output helpers and may still appear on stderr. If a random guard token cannot be
created, the diagnostic remains one prefixed, shell-escaped physical line. Both Actions command
sentinels are rewritten. Source evidence is capped at 4,096 characters. Its encoded representation
is capped at 8,192 characters, with explicit truncation markers. Embedded CR/LF and command-shaped
data are therefore encoded rather than emitted as runner input. Malformed resolver evidence uses the
same guarded output path.

The wrapper supplies `MININGCORE_IMAGE_PIN_RESULT_FILE` as a private machine-readable handoff so
checker diagnostics remain live. The checker uses the central contract and writes exactly one
unresolved canonical image tag per line in central release-target order.

The wrapper limits each read to the configured target count plus one line. It then
accepts only a non-empty, unique, in-order subset of the configured tags before constructing a
warning from matched contract values. Invalid-line diagnostics identify only the safe,
locally derived line number; they never repeat handoff content. Result-file failures also use a
generic diagnostic rather than exposing the private path.

Empty or overlong files, blank lines,
whitespace or carriage-return variants, unknown, duplicate or out-of-order tags, and result-file
creation, read or write failures use structural status 70 and never produce a workflow warning. A
final byte comparison against the canonical serialization also rejects binary contamination and a
missing terminal newline. A standalone checker with no private result file retains its single
readable, comma-separated summary on stderr. Confirmed pin drift remains status 1; only recognized
transient resolution failures use status 69.

> **Branch-protection note:** `Verify reviewed Ubuntu image pins` is deliberately path-filtered and
> does not report a status on unrelated pull requests. Do not configure it as a required status
> check; require the always-running build and release checks instead.

Before tagging a new release, review every release-locked quick-start sentence as well as the
`MININGCORE_VERSION`, `NEXT_VERSION` and `TAG` assignments. For release candidates, keep runnable
installation defaults on the published stable version; candidate selection stays explicit.
For a stable release, put the version flip in the final release-preparation commit selected
for that stable tag, so its README and packaged INSTALL.md select that same stable version.
Use wording that remains true before and after publication, for example: "If the v0.4.0
release page or required assets are unavailable, use the v0.3.0 README." Link to the
previous published stable tag's README as the runnable fallback. Do not describe a temporary
branch or publication state as a permanent fact in the tagged files, claim publication before
it succeeds, or move a tag to repair its docs.
In particular, replace the README's
named stable-version substitution boundary and its release-documentation assertion when the stable
baseline changes.

For a candidate, keep the latest stable baseline explicitly separate from the selected
candidate examples. Update the RC highlights, upgrade matrix, guide index and
`scripts/release/test-release-install-docs.sh` together. Historical release/evidence
versions identify their original behavior and must not be replaced globally.
The extracted archive and packaged-image checks derive the required offline guide from
the tag selection (`NEXT_VERSION`) below. Tag builds reject a mismatch before packaging.
For a stable release such as v0.4.0, ship and link the stable guide
(`docs/upgrade-v0.4.0.md`), not just the last candidate's guide. For local documentation and archive tests,
install Ubuntu's `cmark-gfm` package so link validation uses an independent Markdown
parser. When packaging locally, set `GITHUB_REPOSITORY`
to the GitHub owner/repository that contains the selected commit (including fork builds).
For changes after this candidate, use `## Unreleased (after v0.4.0-rc.3): subject`.
The documentation guard permits this next-cycle heading but rejects unqualified
Unreleased entries and entries still assigned to the previous v0.3.0 boundary. Do not
label a later change RC.3 or invent an RC.4 version just to pass CI.
Keep the 33 pre-RC anchors in the independent frozen baseline under
`scripts/release/fixtures/`; do not regenerate it from edited headings. The release
documentation suite runs mutation tests for these links, both SOLO migration rows
and the separate stable/candidate version inventories. Its new preparation checks
must remain effective with Python optimisation enabled.
The RC.1 headings and upgrade guide are historical version-scoped records: keep
their version labels and anchors at RC.1 for RC.2 and v0.4.0 stable, rather than
renaming them globally. Add new release sections and upgrade deltas instead.
The preparation guard is deliberately release-specific, not a generic SemVer
generator. At the next release, review and update the active version-selection
policy/tests separately while retaining the frozen historical-anchor contract.
Prefer behavioural shell/SQL tests for safety invariants; exact prose assertions
protect reviewed operator boundaries but may be updated with equivalent wording
and matching mutation tests, not bypassed merely to make a copy-edit pass.
The primary Linux `.NET` CI job installs Bash, dash and zsh and sets
`MININGCORE_REQUIRE_SHELL_MATRIX=1` for the documentation suite. Missing shells
fail that job rather than skipping coverage. Local/minimal environments may omit
the flag and skip unavailable optional shells; set it to `1` to require the full matrix.
Do not add a speculative `next-version` or edit assembly constants merely to prepare
this PR: the validated release tag supplies the packaged version and source identity.
Publication must mark `v0.4.0-rc.3` as a prerelease; it must not advance stable GHCR aliases.
After publication, record the actual source SHA, release URL, archive checksums/BUILD-INFO,
runtime version, immutable container tag/digest and prerelease status. Confirm that all
identities match the intended tag and that stable aliases were not advanced. Retain this
release-boundary evidence before promotion; a successful PR build is not publication evidence.

The tagged build injects the validated tag and commit as assembly metadata because development
branches intentionally retain GitVersion's prerelease calculation; the runtime check requires an
exact match before packaging can begin.
This additional source-container gate makes release runs longer but catches Dockerfile-only build
failures before publication.

Record the full SHA of the release-preparation commit as it actually lands on `dev`
(the merge commit, or the resulting squash/rebase commit). Validate and commission
that exact source identity. Tag that recorded SHA, not the later tip of `dev` or
the PR head/synthetic test-merge ref. Later changes may use the next-cycle Unreleased
heading and must not silently enter RC.3 during a gap before tagging. If a later
commit is deliberately selected instead, review its full delta and repeat the
applicable validation/commissioning gates before recording the new release target.

> **Release retry rule:** if any Release workflow job fails, select **Re-run all jobs**.
> Do not use **Re-run failed jobs**. GitHub Actions artifacts are scoped to a run attempt, so the
> collector may be rerun without a successful sibling archive from the earlier attempt and will
> correctly reject the incomplete set.

Prefer a signed annotated tag:

```console
NEXT_VERSION=v0.4.0-rc.3  # Replace with the next unused SemVer version.
RELEASE_COMMIT=REPLACE_WITH_REVIEWED_MERGE_SHA
if [[ "$RELEASE_COMMIT" =~ ^[0-9a-f]{40}$ ]] &&
   git fetch origin dev &&
   test "$(git rev-parse --verify "${RELEASE_COMMIT}^{commit}")" = "$RELEASE_COMMIT" &&
   git merge-base --is-ancestor "$RELEASE_COMMIT" origin/dev; then
  git show --no-patch --format=fuller "$RELEASE_COMMIT" &&
    git tag -s "$NEXT_VERSION" "$RELEASE_COMMIT" -m "Miningcore $NEXT_VERSION" &&
    git push origin "$NEXT_VERSION"
else
  echo "STOP: select the reviewed full commit SHA reachable from origin/dev" >&2
  false
fi
```

If tag creation succeeded and only the push failed, do not rerun the creation
block. Confirm that `git rev-parse "${NEXT_VERSION}^{commit}"` exactly equals the
recorded `RELEASE_COMMIT`, then retry only `git push origin "$NEXT_VERSION"`.
If the target differs or cannot be verified, stop and reconcile it. Never
re-create, move or force-push an existing local or remote release tag. A push
whose acknowledgement was lost may already have succeeded; a normal retry
must not replace a different remote tag.

If signed tags are not configured, use an annotated tag (`git tag -a`) rather than a lightweight
tag. After the first GHCR publication, confirm the package is public and inherits access from this
repository. Do not move or reuse a published version tag; publish a new version instead.

#### Reviewed pins: 2026-09-15

The shared release-target contract pins the **rolling tags** `ubuntu:26.04` and `ubuntu:22.04`.
The corresponding dated tags identify the builds published by the
[official Ubuntu update](https://github.com/docker-library/official-images/commit/811a6c4a94bb0dbb18adbfb290520b6c780eb3b0),
but have different index digests. Each rolling/dated pair resolves to the same Linux amd64 manifest
and configuration. Do not compare a dated tag's index with the rolling-tag pin.

Docker Hub response bytes were SHA-256 verified at all three levels (index, manifest, configuration):

| Ubuntu 26.04 reference | SHA-256 digest |
| --- | --- |
| `ubuntu:26.04` index (pinned) | SHA-256 `513c074113a871b51a8d16ab445c88779d6452d937a164fb5cc479f32668a41d` |
| `ubuntu:resolute-20260901` index | SHA-256 `5212ec9732bb047ef5aed8f477787a11b079527f9f4045e7dd509c282af74b84` |
| Shared Linux amd64 manifest | SHA-256 `e5a4d6262ab5dbc25a85e60550dd7c87fd41a74fe43881534ed8288b2a7a3f8d` |
| Shared Linux amd64 configuration | SHA-256 `e2e49769ecc7948a72b28e9748f2dc881a13f5cea02fc0faa99a7a5607e457f6` |

| Ubuntu 22.04 reference | SHA-256 digest |
| --- | --- |
| `ubuntu:22.04` index (pinned) | SHA-256 `829f6df217bcbae2b371026e81711d1a787c61b2967ad09d015063663ebafbf7` |
| `ubuntu:jammy-20260901.2` index | SHA-256 `ee61c25c29326511cc86dbf6479935edfd62533a14604d1befc69169a5f96255` |
| Shared Linux amd64 manifest | SHA-256 `281c5745f657873d78e5531fc5ba8575f46ab7769b94550ac99543f122679986` |
| Shared Linux amd64 configuration | SHA-256 `bf7f4568d95723d2148bb19c688526d1404ef3302ef024bc1513ad8f533d46c8` |

Ubuntu version labels and runtime configuration remain unchanged apart from creation labels and
legacy build-parent metadata. This comparison does not claim identical root filesystems or packages.
The prior SHA-256 index pins were `2260313b31c8c011cd2eebe728008efac1b3982be73eb71348ea2648d2c0e09b` (26.04)
and SHA-256 `2edbbc5dc405e9612ba3584ce95480277e3eb374407b5505fe26f17df77c7dbc` (22.04); their source record
remains in the [pre-update contract](https://github.com/NINJAK1DD/miningcore/blob/7c3ecff475a4b3a66300e1884cdaa921184cdbac/scripts/release/linux-release-targets.sh).
Keep dated review records when advancing the pins. Every advance requires the complete release matrix.

### Recover an interrupted publication

GitHub Releases and GHCR are separate services and do not provide a shared transaction. The workflow
therefore treats publication as four observable states:

1. **No publication:** no release or version-scoped staging tag exists. Create an unpublished draft
   and upload the tested archives.
2. **Staged container:** the draft has `publication-staging-vX.Y.Z` and, once recorded,
   `CONTAINER-IMAGE.json`. Reuse that digest; never rebuild over it.
3. **Durable release:** the published archives and container record are cryptographically verified.
   Create or verify the immutable full-version tags.
4. **Promoted version:** `vX.Y.Z` and `X.Y.Z` match the recorded digest. When eligible, the newest
   stable release also owns `X.Y`, GHCR `latest` and GitHub's latest-release pointer.

The staging tag is deliberately retained as audit and retry evidence. Before the release becomes
durable, the workflow does not create either full-version container tag and does not move `X.Y` or
`latest`. Every draft is created with GitHub latest disabled. The repository-wide publication job
queues up to 100 release tags, processes one at a time and never cancels an active publication. This
keeps release freshness inspection and mutation inside one serialized boundary. A 60-minute job
timeout bounds head-of-line blocking while preserving all durable state for a full rerun.

Before uploading anything to an existing draft, the workflow requires its exact generated title and
a deterministic collision marker containing the repository, release tag and source commit. This
detects a stale or unrelated same-tag draft that this workflow did not create; it is not an
authorization control because a maintainer with release-write access can reproduce the marker. A
mismatch stops for human review before trusted assets are uploaded. This check applies only while
the release is a draft.

GitHub's release list may briefly lag a successful draft creation, asset upload or publication.
The workflow retries those visibility checks for a bounded period, always pins the retained numeric
release ID during asset work, and fails closed when authoritative state does not converge. Archive
uploads are streamed, use bounded connection, retry and total-time budgets, do not follow redirects,
and preserve GitHub's bounded error response in the failed-job log.

Actions installation tokens are opaque and may use GitHub's stateless `ghs_APPID_JWT` format. The
publisher rejects control characters and escapes curl's private configuration syntax, but does not
validate a token alphabet or parse its contents. Do not add token-format regexes or print a token
while troubleshooting authentication.

When a stable draft is published, the workflow compares it with every other published stable
release and explicitly chooses whether GitHub may mark it latest. After publication, each GHCR
destination is created from the recorded digest and inspected again. An older rerun leaves `X.Y`
unchanged when a higher patch exists in that line and leaves both GHCR and GitHub `latest` unchanged
when any higher stable version exists. A pre-existing immutable version tag with another digest, a
release asset with different bytes, missing recorded state, duplicate or unexpected assets, and any
non-authoritative GitHub or registry response stop with `HUMAN ACTION REQUIRED`; the workflow does
not overwrite the conflict. Registry absence is accepted only from an explicit manifest/name-unknown
or reference-bound not-found response. Authentication and permission errors deliberately fail closed.

For an interrupted tag, inspect both services without changing them. Replace the example values but
do not move the Git tag:

```console
export REPOSITORY=NINJAK1DD/miningcore
export TAG=v0.4.0-rc.3
export IMAGE=ghcr.io/ninjak1dd/miningcore
export STAGING_TAG="publication-staging-$TAG"

release_pages=$(mktemp)
release_json=$(mktemp)
trap 'rm -f -- "$release_pages" "$release_json"' EXIT

gh api --paginate --slurp \
  "repos/$REPOSITORY/releases?per_page=100" > "$release_pages"
jq -e --arg tag "$TAG" \
  '[.[][] | select(.tag_name == $tag)] |
   if length == 1 then .[0]
   else error("expected exactly one matching draft or published release") end' \
  "$release_pages" > "$release_json"
jq '{id,tag_name,draft,prerelease,assets:[.assets[].name]}' "$release_json"
docker buildx imagetools inspect "$IMAGE:$STAGING_TAG"
docker buildx imagetools inspect "$IMAGE:$TAG"
docker buildx imagetools inspect "$IMAGE:${TAG#v}"
```

For a stable release, also inspect `${TAG#v}` with its final `.patch` component removed and inspect
`$IMAGE:latest`. Continue in the same shell. To inspect the recorded digest without relying on
`gh release download` draft handling, download the asset through its authenticated API identifier:

```console
container_record=$(mktemp)
trap 'rm -f -- "$release_pages" "$release_json" "$container_record"' EXIT

asset_id=$(jq -er \
  '[.assets[] | select(.name == "CONTAINER-IMAGE.json")] |
   if length == 1 then .[0].id else error("container record is absent or ambiguous") end' \
  "$release_json")
gh api -H 'Accept: application/octet-stream' \
  "repos/$REPOSITORY/releases/assets/$asset_id" > "$container_record"
jq . "$container_record"
docker buildx imagetools inspect \
  "$(jq -r '.image' "$container_record")@$(jq -r '.digest' "$container_record")"
```

The tag endpoint is not a draft inspection command: GitHub documents it as returning a published
release. The authenticated, paginated list above includes drafts for callers with push access and
the exact-one check prevents an ambiguous tag from being selected. Publication requires GitHub CLI
2.51 or newer because draft discovery uses `gh api --slurp`. Once the list establishes a numeric
release ID, repeated checks within that command use the authenticated ID endpoint instead of
sweeping every release again. Release title and notes may be edited after publication; recovery
identity then comes from the tag, release ID, state and immutable asset/container evidence.

Do not manually edit the generated title or remove the collision marker while publication remains a
draft. If the workflow stops on either check, first compare the draft ID, author and audit history
with the failed workflow run and confirm that the Git tag still resolves to the recorded source
commit. When that evidence proves the draft belongs to this workflow and only its presentation was
edited, restore the exact generated title (for example, `Miningcore vX.Y.Z`) and original marker
before using **Re-run all jobs**. If ownership cannot be established, preserve the draft, assets and
run logs for review; only after confirming that it is unrelated should a maintainer delete the
draft. If a staging tag remains, complete the orphan-tag evidence and cleanup procedure below before
rerunning all jobs to create fresh workflow-owned state. Never make an unrelated draft pass by
copying the public marker.

If a retention policy prunes the staging tag after publication has completed, a rerun remains safe
when the release record and at least one immutable GHCR version tag still matches the recorded
digest. Any other immutable tag that is present must also match; conflicts fail closed. The
matching tag proves the digest remains live, and promotion safely recreates a missing sibling from
that digest. A missing staging tag while the release is still a draft remains a hard stop because no
durable promoted tag can prove the recorded content.

An orphaned staging tag with no matching draft or published release is also a hard stop. Preserve
its digest, registry metadata and failed-run logs first. After establishing that no release record or
public version tag ever referenced it, a maintainer may delete only that orphaned staging tag and use
**Re-run all jobs** to restart publication. Never delete a staging tag merely to bypass a digest or
asset conflict.

If the evidence is internally consistent, open the failed Release workflow run and select
**Re-run all jobs**. Do not use **Re-run failed jobs**, because the tested archives belong to one run
attempt. The rerun verifies existing assets, reuses the exact staged digest, and continues from the
first incomplete state. GitHub's server-computed SHA-256 and size avoid repeated
archive downloads when available; older records fall back to download-and-compare verification. If
a command above fails for a reason other than an
authoritative not-found response, or any digest/asset differs, stop: preserve the tag, draft, assets,
container tags and failed-run logs for review. Never delete, move, rebuild over, or manually replace
publication evidence to force the services to agree.
