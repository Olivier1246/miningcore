# Configuration guide

Miningcore reads JSON with comments. Start with [`config.example.json`](../config.example.json), copy
it to `config.json`, and replace every `CHANGE_ME` placeholder. Strict JSON editors may complain about
comments even though Miningcore accepts them.

For a smaller topology-specific starting point, choose a direct, multi-coin, merged-mining or
distributed-recorder file from the [example configuration index](../examples/README.md).

Upgrading an existing pool? Preserve its configuration and credentials. RC.3 adds no configuration
keys; use its [upgrade and soak checklist](upgrade-v0.4.0-rc.3.md). The
[RC.2 checklist](upgrade-v0.4.0-rc.2.md) covers the timestamp setting, PPS relay
key requirements and the distinction between local and database-wide payout pause.

Miningcore preserves JSON string values in both the cluster configuration and bundled or
operator-supplied coin-template files. Content that resembles an ISO date remains the exact string
the operator configured; it is not silently converted to a date or rewritten for the host's locale
or time zone. This policy applies to configuration files, not daemon RPC, Stratum or
recovery-journal JSON readers.

The machine-readable [`config.schema.json`](../src/Miningcore/config.schema.json) validates shared
typed structure before CLR binding. It is not an exhaustive catalogue of coin-family extension
fields carried through `JsonExtensionData`; use the reviewed examples and the
[coin-specific guidance](#coin-specific-extension-fields) for those settings.

| Task | Section |
| --- | --- |
| Choose a complete example topology | [Example configurations](../examples/README.md) |
| Configure a pool and miner difficulty | [Pool basics](#pool-basics) |
| Configure a coin-family-only field | [Coin-specific extension fields](#coin-specific-extension-fields) |
| Isolate API, admin, metrics and Stratum ports | [API listener isolation](#api-listener-isolation) |
| Configure log rotation | [Log files and rotation](#log-files-and-rotation) |
| Authenticate a remote PostgreSQL server | [PostgreSQL TLS and migration](postgres-tls.md) |
| Verify daemon HTTPS/WSS certificates and provision private CA trust | [Daemon RPC TLS](rpc-tls.md) |
| Migrate Beam, Conceal and Warthog REST daemon TLS and redirect behavior | [Daemon REST endpoints](rpc-tls.md#beam-conceal-and-warthog-rest-endpoints) |
| Configure database command limits or migrate an unlimited timeout | [PostgreSQL command timeout](postgres-command-timeout.md) |
| Configure payout precision | [Bitcoin-family payout precision](#bitcoin-family-payout-precision) |
| Configure default non-custodial Bitcoin SOLO | [Bitcoin direct-coinbase SOLO](#bitcoin-direct-coinbase-solo) |
| Enable direct Bitcoin-family PPS | [Bitcoin-family PPS](#bitcoin-family-pps) |
| Enable Litecoin–Dogecoin merged mining | [LTC/DOGE merged mining](#ltcdoge-merged-mining) |
| Protect emergency share persistence | [Share recovery storage](#share-recovery-storage) |
| Validate an edited file | [Validate changes safely](#validate-changes-safely) |
| Produce a credential-safe diagnostic summary | [Safe configuration dumps](#safe-configuration-dumps) |

For symptom-first diagnostics, use [Troubleshooting](troubleshooting.md).
Existing v0.3.0 operators should also follow the
[v0.4.0-rc.1 upgrade checklist](upgrade-v0.4.0-rc.1.md) for notification, database,
daemon TLS and connection-admission changes before normal startup.

## Safe configuration dumps

```console
dotnet Miningcore.dll -c /etc/miningcore/config.json --dumpconfig
```

`-dc` is the short alias. The command reads the specified file and emits a **lossy diagnostic
projection**, not a configuration export. It exits without starting listeners, connecting to
databases or daemons, loading coin-template files, importing shares, or configuring file logging.
It uses the normal JSON/schema loading policy, but does not run live deployment validation or
resolve environment credentials. Consequently success does not prove a deployment is usable.

The JSON envelope contains `diagnosticFormatVersion: 2`, a notice, and `configuration`. Explicitly
reviewed numeric/boolean settings, bounded enum names (for example `PPLNS`, not its numeric value)
and section structure are included. Pool and daemon arrays preserve **config-file order**, so an
operator can map each index back to the original file when sharing the dump; IDs/coin names are
not disclosed. Numeric Stratum port keys are retained and ordered numerically. Object properties
from all policies are sorted by emitted name; the envelope retains the fixed order
`diagnosticFormatVersion`, `notice`, `configuration`. Null sections stay null. Reviewed strings use three
states: null (absent), `[blank]` (empty or whitespace-only), and `[set]` (nonblank). These describe
input shape, not runtime effectiveness: a blank certificate path is ignored by PostgreSQL setup,
whereas a whitespace password can be significant. Values are never modified, and markers do not
prove validity, file existence or successful authentication.

Exceptions are explicit bounded metadata, never raw strings:

- `logging.level`: `trace`, `debug`, `info`, `warn`, `error`, `fatal`, `off` (case-normalized), null,
  or `[omitted]` for any other value.
- `api.listenAddressCategory` and `pools[].ports.<port>.listenAddressCategory`: null (absent),
  `blank` (empty/whitespace), `any` (wildcard/unspecified address), `loopback`, `private`
  (RFC1918, IPv4/IPv6 link-local or IPv6 unique-local), or `other` (including invalid values).
  IPv4-mapped IPv6 is normalized. RFC6598 shared/CGNAT space (`100.64.0.0/10`) is not RFC1918
  private space and deliberately remains `other`. These are input categories, not effective bind
  results; defaults/validation still apply at startup. No DNS or network lookup occurs.
- `coinTemplatesCount`, `adminIpWhitelistCount`, `metricsIpWhitelistCount`, `ipWhitelistCount`
  and `proxyAddressesCount`: array length, or null for an absent array. Elements are never read.

Brackets deliberately distinguish presence/omission markers (`[blank]`, `[set]`, `[omitted]`) from
bare category vocabulary (`blank`, `any`, etc.); matching `[blank]` alone will not find blank listeners.

The following audit defines which actual values/payloads are omitted; reviewed string fields can
still have presence markers as described above:

| Surface | Omitted from diagnostic output |
| --- | --- |
| PostgreSQL | Host, database, user, password, TLS certificate/private-key paths and TLS password |
| Daemon RPC and auxiliary daemons | Host, user, password, category, HTTP path, API keys and all extension payloads, including nested merged-mining configuration |
| Pool and payout configuration | IDs, coin names, addresses, public keys, wallet passwords/private keys, all `payoutSchemeConfig` data and all extension payloads |
| API and Stratum TLS | Certificate paths and passwords; listener addresses and address allowlists are also omitted |
| SMTP and Pushover | Host, usernames, passwords, token, sender and recipient identities |
| Share relays and ZeroMQ configuration | URLs, topics, shared encryption keys and nested extension endpoints |
| Logging, recovery, templates and labels | All filenames, directories, template paths/content, free-form labels and coinbase text |
| Unknown fields | Names and values are not traversed or emitted, including numeric/boolean extension values and names resembling allowed fields |
| Environment | No environment dump or credential resolution; the admin API token and PostgreSQL environment credentials are not included |

All arbitrary configuration string values are omitted, even apparently harmless names: credentials can
be embedded in URLs, paths, identifiers or extension keys. Allowlists are specific to exact CLR
types and members, not recursive property-name matching. New runtime fields and derived types
are not automatically admitted. Unreviewed types and invalid enum values are represented by
`[omitted]` if encountered in a reviewed slot. Runtime configuration objects, extension dictionaries,
JSON converters, the schema, API serialization and normal startup behavior are unchanged.

Unreadable files, malformed JSON, schema failures and invalid command arguments on the dump path
produce a nonzero exit code and a fixed diagnostic with one category: `usage`, `unreadable`,
`invalid-json`, `schema-invalid`, `invalid-configuration` (including duplicates or binding/syntax
policy errors), `output-unavailable` (for example closed stdout), or `internal`. Only read-stage
I/O failures for the user configuration are called `unreadable`; a missing, inaccessible or
malformed bundled `config.schema.json` is an installation failure (`internal`). Projection
or output failures are not blamed on the file. Internal failures advise checking the installation
and diagnostic tooling without disclosing paths or exception details.
No input values, exception text or file paths are included. Start
with the named category. For configuration errors, inspect the original file privately and check the schema and reviewed
coin-family examples for extension spelling. Unknown extension fields are not validated by this
summary. Normal startup can give detailed errors **but may start services if validation succeeds**;
use a controlled environment and do not publish its logs unreviewed.
Detailed errors from **normal startup and other commands** are outside this boundary;
review those logs before sharing. This command is not a global log-redaction feature. The summary
still exposes topology, numeric settings and feature switches: share it only with appropriate
recipients. It cannot prevent a user deliberately encoding a secret in an allowed numeric setting.

Help (`-h`, `-?`, `--help`) and version (`-v`, `--version`) take precedence over a dump without
reading its file. Parsing remains guarded: malformed options encountered before help produce safe
usage failures. A dump retains precedence over schema generation and recovery commands; it never
executes them. The conservative pre-scan also guards dump-looking tokens supplied as another
option's value or after `--`. Space, `:` and `=` separators share the parser's explicit policy.

For source/version boundaries, the upstream full-dump behavior, the fork's inherited `null`-output
bug, and credential-rotation guidance, see the
[release notes](releases.md#v040-rc1-credential-safe-configuration-dumps).

Do not round-trip the diagnostic JSON into Miningcore, use it as a backup, or use it to check
spelling in omitted extension fields. Keep the original configuration under service-account-only
permissions and use the schema and reviewed examples when editing it. No unsafe export switch is
provided. Check `diagnosticFormatVersion` before consuming this summary programmatically.

### Maintaining the diagnostic contract

Every public property of a reviewed type must have exactly one explicit value, presence, count,
category or excluded policy. Tests check both CLR types and emitted JSON names (including generated
`Count`/`Category` suffixes). New properties remain omitted at runtime until reviewed, but fail the
inventory test rather than silently losing diagnostic usefulness.

After intentionally changing the public example or projection, rebuild Miningcore and regenerate
the reviewed snapshot from the repository root. On Linux (Bash, Python 3 and .NET):

```console
bash scripts/release/update-config-diagnostics-snapshot.sh
```

On Windows or another host with PowerShell 7 (Windows PowerShell 5.1 is not supported):

```powershell
pwsh -NoProfile -File scripts/release/update-config-diagnostics-snapshot.ps1
```

Both helpers use the Debug build by default (pass `Release` to Bash or `-Configuration Release` to
PowerShell), accept only the checked-in public example, and write UTF-8 without a BOM, with LF line
endings, only after a successful command and JSON/format-version/configuration-object validation.
Review the diff in `src/Miningcore.Tests/Fixtures/config-diagnostics-v2.json`; do not blindly accept
new output fields. The snapshot is a review gate, not automatic approval of a wider output policy.
The shared isolated failure-preservation suite exercises both helpers in CI and can be run on
Linux with `python3 scripts/release/test-config-diagnostics-snapshot.py` (requires Bash, Python 3
and PowerShell 7; missing interpreters fail the suite). It does not use a real configuration.
CI also runs the same PowerShell contract on Windows. To run it locally on Windows, use
`python scripts/release/test-config-diagnostics-snapshot.py PowerShellSnapshotHelperTests`
with Python 3, PowerShell 7 and the .NET 10 SDK installed. The Windows fixture builds a small
test-only executable to simulate `dotnet`; it does not execute Miningcore or use live configuration.
Both helpers strip a leading UTF-8 BOM, reject invalid UTF-8, and suppress child-process stderr
on success as well as failure. Failure wording may differ by platform; the shared contract is
nonzero exit, preservation of the old fixture, and no replay of child stderr.

CI retains the exhaustive 60-case subprocess information-option matrix. For a faster local pass,
exclude its `ExhaustiveCli` trait; eight representative combinations remain in the ordinary suite:

```console
dotnet test src/Miningcore.Tests/Miningcore.Tests.csproj --filter "Category!=ExhaustiveCli"
```

Design references: [OWASP logging data exclusions](https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html#data-to-exclude)
and [Json.NET extension-data serialization](https://www.newtonsoft.com/json/help/html/T_Newtonsoft_Json_JsonExtensionDataAttribute.htm).

## Main sections

| Section | Purpose |
| --- | --- |
| `logging` | Console/file output and log level |
| `api` | Public REST API, admin/metrics ports, TLS and rate limits |
| `coinTemplates` | Additional operator-supplied coin-definition files |
| `cryptonightMaxThreads` / `equihashMaxThreads` | Native proof-validation concurrency limits |
| `persistence.postgres` | Database connection used for shares, blocks and payments |
| `paymentProcessing` | Cluster-wide payout scheduler |
| `statistics` | Hashrate window, update interval and retention |
| `banning` | Cluster-wide junk, login and invalid-share policy |
| `notifications` | Administrative email and Pushover; see [activation policy](notifications.md) |
| `pools` | Wallet, Stratum ports, daemons, payout policy and coin-specific options |
| `shareRecoveryFile` | Write-through emergency journal used when PostgreSQL is unavailable |
| `shareRecoveryStateDirectory` | Independent service state for fatal latches, journal-tail anchors, and import-retirement markers |
| `shareRelay` / `shareRelays` | Advanced distributed sender/receiver topology |

Do not store a production configuration in Git. It contains database, daemon, mail and possibly TLS
secrets. Restrict the file to the service account.

### SMTP transport migration

Set `notifications.email.tlsMode` explicitly before upgrading any installation with
a nonblank administrative email recipient and `notifications.admin.enabled: true`.
Active notification senders are checked at startup, and every delivery
checks the setting again. An omitted mode stops startup when administrative email is
selected; an unrecognised value is rejected when the configuration is loaded, even if
email is disabled. Use `"implicitTls"` for port 465 (TLS begins before the
SMTP greeting) and `"startTls"` for ports 25 and 587 (STARTTLS is mandatory). Explicit
TLS modes may use a custom port, but ports 25/587 cannot use implicit TLS and port 465
cannot use STARTTLS. The server certificate must have a trusted, valid chain and match
the configured host. A missing STARTTLS extension, failed upgrade, or invalid
certificate stops delivery before SMTP authentication. No automatic fallback occurs.
Certificate revocation checking remains enabled. Ensure the service can reach
the certificate authority's CRL or OCSP endpoints; a failed check may stop
delivery, and revocation lookups may outlast the critical alert's short timeout.

For a deliberately unauthenticated relay on the same host, use `"localPlaintext"` with
`host` set to a numeric loopback address such as `127.0.0.1` or `::1` and omit both `user`
and `password`. This mode rejects other destinations and credentials. A relay that
requires credentials must provide TLS instead. If changing from a DNS name to a
loopback address for a TLS relay, ensure its certificate covers the address, or keep
the matching DNS name with `startTls`/`implicitTls`.
Relays in separate Docker containers normally have non-loopback addresses and
therefore need TLS; only relays sharing the same network namespace can use the
loopback plaintext mode.

`persistence.postgres.commandTimeout` accepts whole seconds from **1 to 86,400**;
omitted/null uses **300 seconds**, while the shipped example explicitly uses
**60 seconds**. Explicit **zero (unlimited) is rejected**, as are
negative and oversized values, in normal and `-rs` recovery startup. This is a
command timeout, not a connection/cancellation timeout or an entire-transaction
deadline. Review [the timeout policy and migration guidance](postgres-command-timeout.md)
before changing it for maintenance, payouts or recovery.

Distributed sender/receiver roles have additional durability, security and database requirements.
Start with the maintained [relay example pair](../examples/README.md#distributed-recorder-layout),
then follow the dedicated [share-relay guide](share-relays.md).

## Pool basics

Every enabled pool needs a unique `id`, a matching entry from `coins.json`, a pool wallet `address`,
one or more daemon RPC endpoints and at least one Stratum port in `ports`.

For the newer Scrypt definitions, consult the
[source and compatibility record](scrypt-coin-definitions.md). A definition records a reviewed
daemon contract; it does not make every Scrypt or AuxPoW protocol interchangeable. In particular,
researched AuxPoW-capable definitions are withheld until daemon-backed direct submission or explicit
child-proof support is verified, and Quai Scrypt requires a dedicated non-Bitcoin job protocol.
Neither is advertised merely because the underlying proof-of-work function is Scrypt.

Hybrid and proof-of-stake-derived Bitcoin-family daemons may require a raw compressed public key to
construct the pool payout destination. Miningcore uses `pools[].pubKey` when configured and otherwise
uses the `pubkey` returned by `validateaddress`. Set `pubKey` explicitly when the daemon omits that
field. BlockChainCoinX requires this setting; startup fails with a pool-specific diagnostic if it is
missing or malformed.

Every configured pool entry, including a disabled pool, must retain a non-null per-pool
`paymentProcessing` object. Its `enabled` flag selects the pool's accounting/payout contract;
it is not a general recovery pause. LTC/DOGE merged mining, PPS and direct SOLO require it enabled.
For other pools it may disable payment participation; do not remove the object or replace it with JSON `null`. Normal startup rejects a
missing object before pool, API or payout services start. The `-rs` share-recovery command does not
consume or validate this live-service setting.

Cluster payment-processing states (changes require a stop and restart):

| Cluster settings | Contract |
| --- | --- |
| `enabled: true, paused: false` (pause defaults to false) | Run payouts/reconciliation when at least one enabled pool participates and topology permits it. Disabled pools cannot activate the processor. |
| `enabled: true, paused: true` | Suspend the entire processor for every pool in this process; preserve enabled pool accounting and all persistence checks. |
| `enabled: false, paused: false` | No local processor; supported only where the deployment permits it. Not a substitute for required merged-mining/PPS/direct-SOLO processing. |
| `enabled: false, paused: true` | Invalid live configuration. |

Paused processing suspends wallet payouts, block classification/reward allocation and retention.
Ordinary shares, PROP/PPLNS effort, synchronous PPS liability/balance credits, block candidates and
recovery journals continue. The pause never acquires or clears payout ownership. It cannot stop
another process using the wallets; follow the [restart and recovery sequence](database.md#restart-only-payout-pause)
on all payout-capable nodes. Resume retains the normal durable-marker and advisory-lock checks.

The generated JSON schema deliberately leaves the per-pool object structurally optional because
the same schema is used after recovery has discarded unused live-service settings. Normal startup's
mode-aware configuration validator is the authoritative requirement; do not add the property to the
schema's required list, because that would prevent `-rs` from loading its sanitized configuration.

The configured Stratum `difficulty` is the initial fixed difficulty. A `varDiff` block allows the pool
to adjust it toward a target share interval. A miner can request a supported starting difficulty with
`d=VALUE` in its password.

Each Stratum port may set `difficultyGraceSeconds` to an integer from `0` through
`300` (default `30`). It bounds acceptance at a retired work assignment after a
difficulty change; `0` disables retired-target grace. Complete requests received
within grace retain their original credit despite server processing backlog.
After expiry, retained work must meet the current target and receives current
credit. See [issued difficulty and in-flight grace](difficulty-assignment-grace.md)
for protocol compatibility and BLAKE2b's separate immutable-target policy.

Shipped miner-facing examples expose low and high starting tiers with VarDiff enabled. Their common
15-second target, 90-second retarget interval and 30% variance band are commissioning baselines, not
hardware classifications. Select the tier that produces prompt first shares, then verify accepted
share cadence under the real miner fleet. Receiver-only and auxiliary-only examples deliberately do
not advertise duplicate dormant tiers. See the [example index](../examples/README.md) for the audited
common and coin-specific defaults.

Each `ports` entry must contain an endpoint object. The endpoint's `listenAddress` may be omitted to
use the `127.0.0.1` default, but the endpoint object itself must not be replaced with JSON `null` for
an enabled internal Stratum listener. Listener validation remains deferred for disabled and relay-only
pools. An enabled relay-only pool with a null entry logs a startup warning, and that unusable entry is
omitted from the public pool API without modifying the retained runtime configuration.
Public endpoint responses use a dedicated API projection that has no TLS credential fields or trusted
PROXY-protocol peer allow-list. Those values remain available only to the running service and cannot
be introduced into the public response by an internal same-type mapping.

## API listener isolation

`api.port` serves the public REST API and WebSocket notifications and defaults to `4000` when
omitted. Setting `api.adminPort` moves
`/api/admin` to a dedicated listener, while `api.metricsPort` moves `/metrics` to another dedicated
listener. A configured dedicated route is unavailable on the public port, and public routes are
unavailable on either dedicated port. Omitting an optional port retains the legacy shared-port
behavior for that route.

If `adminPort` is omitted, `/api/admin` remains reachable through the public listener. Configure the
reverse proxy to deny that path unless the existing admin IP whitelist and firewall are the intended
protection; publishing only `api.port` does not isolate a shared administrative route by itself.
If `metricsPort` is omitted, `/metrics` also remains on the public listener; a public reverse proxy
must deny that path unless exposing the metrics endpoint is intentional. Miningcore evaluates the
proxy connection's source address, so a same-host proxy normally appears as trusted loopback.

Every explicit API port must be unique and between 1 and 65535. An API listener conflicts with an
enabled local Stratum endpoint only when both use the same port and their bind addresses overlap;
the IPv4 wildcard overlaps every IPv4 address, while the dual-stack IPv6 wildcard overlaps both
IPv6 and IPv4 addresses. IPv4-mapped IPv6 addresses are treated as their equivalent IPv4 address.
Every configured port for an enabled internal Stratum listener must also be between 1 and 65535;
port `0` is rejected rather than creating an unpredictable ephemeral mining endpoint.
For clarity, `listenAddress: "*"` means all IPv4 interfaces (`0.0.0.0`); use `"::"` when a
dual-stack IPv6-any listener is required.

Enabled Stratum endpoints may reuse the same numeric port only when they bind distinct,
non-overlapping specific addresses. The default address is `127.0.0.1`; identical addresses,
IPv4-mapped equivalents, and any pairing covered by an IPv4 or dual-stack wildcard are rejected
before pools start. Startup reports every overlapping pair in one validation pass and identifies
both conflicting pools and their effective endpoints.

### Stratum connection admission

All ports of a pool share a default connection admission policy. Configure
`pools[].connectionAdmission` to size rate, burst, concurrent-connection and retained
identity limits for the fleet. Defaults permit 200 pool-wide startups and 100 more
per second, with 4,096 live dispatches; one client address gets a 32-startup burst,
two per second and 256 concurrent dispatches. See [Stratum connection admission](stratum-connection-admission.md)
for all controls, PROXY trust, NAT sizing, expiry, metrics and recovery.

### Stratum listener reservation

#### Reservation lifecycle

Normal startup reserves every enabled internal Stratum socket in one cluster-scoped phase:

1. Miningcore creates, configures and binds the complete listener set.
2. No pool can announce `Online` until every bind succeeds.
3. A failure releases every socket acquired by that attempt and stops the complete cluster.
4. The retained sockets are handed to their Stratum accept loops; Miningcore never probes, closes
   and later rebinds them.
5. `Listen` is deferred until the owning pool finishes initialization, preventing miners from
   waiting in an accept backlog during daemon synchronization or first-job setup.

The startup error identifies the pool, effective endpoint, socket classification and native error.
Reserved listeners are exclusive and do not enable `SO_REUSEADDR`; reuse-enabled sockets do not
provide deterministic ownership across the supported operating systems.

#### Connection shutdown behavior

Accepted sockets start with abortive-close protection. OOM termination, forced container stop,
process failure and independent cancellation therefore normally release the endpoint promptly.
Only a genuine peer-initiated EOF disarms that protection and closes gracefully. Bytes already
written to the network may drain with FIN, but Miningcore does not drain its application send queue
during shutdown.

Fail-stop, banned-client, pre-dispatch, malformed-request, TLS-handshake, handler-failure and send-
timeout paths remain abortive. These are implementation guarantees; operators should diagnose the
named endpoint rather than changing socket-reuse policy.

#### Restart retry budget

An unclean stop can leave a local `TIME_WAIT` entry. Startup retries only
`AddressAlreadyInUse` failures, using one cluster-wide retry-delay budget totalling up to 90
seconds. Scheduled waits do not multiply with listener count.

The 90 seconds is not a hard wall-clock deadline: bind duration and scheduler overshoot are
additional and normally small. Earlier sockets stay reserved without listening while a later
endpoint consumes the budget. A genuinely occupied port exhausts the allowance and then fails the
whole cluster; no partial pool set starts.

Configure the service manager's startup timeout to cover the retry-delay budget, binding overhead
and normal pool initialization. See [Troubleshooting](troubleshooting.md) for safe endpoint and
process checks.

#### Address suitability

IPv4 broadcast and IPv4/IPv6 multicast addresses are rejected statically. IPv4 loopback addresses
throughout `127.0.0.0/8` and IPv4 link-local addresses in `169.254.0.0/16` remain valid configuration;
whether a specific address can be used on this host is decided authoritatively by the retained bind.
Miningcore also rejects subnet-directed broadcast identities positively identified from active local
IPv4 interface addresses and masks. Interface enumeration is not used to reject ordinary unicast
addresses, so containers, dynamic interfaces and failover addresses still rely on authoritative bind.
The active IPv4 subnet snapshot is captured once per validation or reservation pass and is used only
for positive directed-broadcast rejection, so one pass cannot classify ports from different host
interface snapshots.

For IPv6 link-local addresses, include the correct interface scope where the operating system
requires it. A missing or incorrect scope fails startup safely rather than leaving a partial pool set.
Dedicated listeners bind to the same `api.listenAddress` and use the same TLS certificate as the
public API, so retain the admin/metrics IP whitelists and restrict the ports with the host or network
firewall. Reverse proxies should publish only `api.port`; a local Prometheus service normally
scrapes `127.0.0.1:metricsPort`.

Permissive browser CORS remains enabled for public REST and WebSocket routes, but not for
`/api/admin` or `/metrics`. This applies on both dedicated and shared listeners and does not affect
Prometheus or other non-browser scrapers. Browser dashboards that previously read `/metrics`
directly across origins must use a deliberately secured same-origin telemetry service.
Protected admin and metrics responses produced by the API pipeline send
`Cross-Origin-Resource-Policy: same-origin`, `Cache-Control: no-store` and
`X-Content-Type-Options: nosniff` on success and on listener, rate-limit, whitelist, authentication,
credential-unavailable or method rejection. Protocol errors rejected by Kestrel before the request
enters the pipeline cannot carry these application headers.

The resource policy blocks eligible
cross-origin no-CORS subresource use, but does not generally prohibit navigation or iframe
embedding. CORS and these headers limit how a browser can use the response; they do not prevent the
request or replace the listener, IP, authentication, TLS and firewall controls above.

Once listener,
rate-limit and IP checks pass, the metrics route accepts only the exact, case-sensitive `GET` and
`HEAD` method tokens; unsupported methods return an empty `405 Method Not Allowed` with
`Allow: GET, HEAD`. Exact scrapes bypass the public API rate limiter, while rejected lowercase,
mixed-case and unsupported method tokens remain throttled.

The admin IP whitelist is necessary but not sufficient. Every `/api/admin` request also requires the
bearer token provided through `MININGCORE_ADMIN_API_TOKEN`; there is intentionally no JSON property
for this secret. The value must contain exactly 64 hexadecimal characters. Missing or invalid token
configuration disables administrative requests while the pool continues running. See
[Administrative API security](admin-api-security.md) for systemd and Docker provisioning, TLS
requirements, request verbs and rotation.

Normal startup enforces the port range and conflict rules for an enabled API after configuration
loading. The JSON schema intentionally leaves listener-port values unconstrained. Stratum listener
checks apply only to enabled pools with internal Stratum enabled. If a disabled pool retains
internal Stratum endpoints, Miningcore logs that their validation was skipped and validates them
when the pool is enabled. Endpoint validation is also skipped for an enabled relay-only pool because
`enableInternalStratum: false` means its local `ports` are not bound; changing that setting to true
validates the endpoints before startup. Case-variant duplicate names remain errors in schema-bound
configuration objects. The intentionally free-form `payoutSchemeConfig` object is exempt because
its keys are consumed by payout-scheme implementations rather than bound to CLR properties.

### Recovery-mode configuration handling

`-rs` share recovery opens neither API nor Stratum sockets and does not initialize mining, hashing
or native solver runtimes. Miningcore prints a recovery-mode diagnostic and rebuilds the cluster
configuration from an explicit allowlist: `logging`, `persistence`, `pools`, `shareRecoveryFile`,
`shareRecoveryStateDirectory` and optional `coinTemplates`. Other top-level live settings are
discarded while the JSON is streamed, so malformed or duplicate API, statistics, relay, banning,
notification, NiceHash, memory, mining-concurrency and cluster-identity settings cannot block an
emergency import or recovery-state command. Recovery rebuilds `logging` from only the console
`level` and `enableConsoleColors` fields it consumes; malformed file-only settings are discarded,
while those two console fields remain strictly typed. If `logging` is absent, null or malformed as
a whole, Miningcore synthesizes the default informational, non-coloured console configuration so
the one-shot command remains visible. Other allowlisted settings retain strict duplicate, schema
and CLR-binding validation because recovery consumes them.

After strict duplicate and case-variant checks, recovery rebuilds every pool object from the only
pool fields it consumes: required `id` and optional string `coin` metadata. It discards every
live-only field, including cluster instance identity, enabled state, Stratum listeners, wallet and
daemon settings, payout and banning policy, reward recipients, timing values and extension data.
Empty `ports` and `daemons` placeholders satisfy the configuration schema without starting those
services. Damaged or stale live-pool values therefore cannot block recovery, while ambiguous names
and missing or malformed
pool identity remain errors.

Pools may all be disabled during import. A non-empty pool collection
with unique, non-empty IDs and complete `persistence.postgres` settings remains mandatory. Those
IDs form a fail-closed import allowlist: every journal record must name one exactly. An unknown,
missing or mistyped record pool ID stops recovery before the pending marker, database transaction
or manifest registration so the operator can inspect the journal and add an intentional historical
pool explicitly.

Before import, Miningcore checks share-table partition coverage for every configured recovery pool
ID, including pools whose discarded live configuration had them disabled. After validating the
complete journal, it also checks the AuxPoW block-idempotency indexes when any record that would be
inserted uses a declared merged-mining block type. This evidence-driven check does not depend on the
discarded live `mergedMining` extension and runs before the import transaction or pending marker.

Optional template metadata is best-effort notification enrichment. Valid custom `coinTemplates`
paths are retained, non-string array entries are removed, and a malformed non-array value is
discarded. Miningcore attempts to assign loaded templates to every configured pool, including
disabled pools. Missing template files, missing pool coin metadata and undefined coins warn without
blocking the import; recovered block notifications may be skipped when no template is available.
Normal startup remains strict and rejects stale live-pool or template configuration.

### Containers and reverse proxies

Container host traffic does not appear as container loopback. To publish protected ports to host
loopback, use a user-defined bridge with a fixed gateway, add that gateway to both IP whitelists,
and verify the observed source address before relying on it:

```console
docker network create --driver bridge \
  --subnet 172.30.56.0/24 --gateway 172.30.56.1 miningcore
```

```json
"adminIpWhitelist": [ "172.30.56.1" ],
"metricsIpWhitelist": [ "172.30.56.1" ]
```

Choose another unused private subnet when this example overlaps an existing host or Docker network,
then use that network's fixed gateway in both whitelist entries.

Then start the container with `--network miningcore` and publish only the protected ports that the
host actually needs:

```console
-p 4000:4000 \
-p 127.0.0.1:4001:4001 \
-p 127.0.0.1:4002:4002
```

For a containerised Prometheus service, place both containers on a dedicated network and whitelist
Prometheus's predictable address instead. Do not assume Docker host traffic will appear as
`127.0.0.1` inside Miningcore.

See [API and monitoring](api.md#configuration) for the route matrix and post-upgrade checks.

## Coin definitions and native resources

Miningcore always loads the bundled `coins.json` beside the application. `coinTemplates` can add
operator-owned definition files after it. Keep custom files outside the versioned application
directory, validate every changed network and hashing field, and retest them after an upgrade.
Duplicate properties inside one file are rejected; an intentional definition in a later file can
replace one loaded earlier.

`blockSerializer` is not a supported coin-template field. Earlier releases exposed a public
`BitcoinTemplate.BlockSerializer` property but no production path read it, so setting it never
changed block wire serialization. Template loading now rejects the property case-insensitively
instead of silently retaining or discarding it. Remove the field only when the coin uses
Miningcore's standard family serializer; a coin that requires different block framing needs an
explicit typed implementation and serialization tests before it is safe to enable.

Bitcoin-family version rolling is a per-template capability. Strict-chain-ID templates set
`disableVersionRolling: true`; reviewed ordinary templates may declare `versionRollingMask`, and
`versionRollingConsensusMask` records bits that must never be miner-controlled. Miningcore
validates these fields before opening listeners and intersects miner requests with the pool-owned
mask. The absence of all three fields retains the compatibility default; it is not evidence that a
custom template has received a source audit. See
[Bitcoin-family version rolling](version-rolling.md) before editing a custom template.

Native proof validation can consume substantial CPU and memory:

- `cryptonightMaxThreads` limits cluster-wide CryptoNight validation concurrency.
- `equihashMaxThreads` limits parallel Equihash solvers; each additional solver can add roughly 1 GiB
  to peak memory use.
- CryptoNote/RandomX pool extensions such as `randomXVmCount`, `randomXFlagsAdd` and full-memory flags
  are CPU- and coin-specific. Measure them on the production-class host before raising concurrency.
- Equihash-family pools can require a wallet-controlled `z-address` depending on the coin and payout
  path.
- Vertcoin/Verthash requires the correct `verthash.dat`; set `vertHashDataFile` in the pool extension
  data when the file is not in Miningcore's working directory.

Do not copy a setting from a different coin merely because it uses the same broad family. Read the
coin definition and daemon/wallet documentation together.

### Coin-specific extension fields

Pool, daemon and payment extensions let coin families expose settings that are not common to every
Miningcore pool. Examples include Bitcoin-family `addressType` and `gbtArgs`, daemon-level ZMQ
notification settings, and CryptoNote or Equihash tuning fields. These values intentionally pass
through the shared JSON schema as extension data and are bound only by the matching coin-family
implementation.

Scope is part of the contract. For Bitcoin-derived pools, place `minimumConfirmations` on the pool
object because payout reconciliation consumes it there. Place `zmqBlockNotifySocket` and optional
`zmqBlockNotifyTopic` on an individual daemon endpoint because template notification consumes them
there. Moving any of these fields between those objects makes the setting ineffective and is
rejected in shipped examples.

That flexibility means a structurally valid key can still be ineffective when placed at the wrong
level or copied to an unrelated coin family. Start from the matching file in the
[example configuration index](../examples/README.md), retain its exact camel-case spelling and
nesting, and verify the daemon or wallet feature during staged startup. CI derives the permitted
pool, daemon and payment fields from each family's concrete runtime contracts and rejects unknown,
mis-cased, wrong-family, wrong-scope and wrong-typed extension values in every shipped example.

## Log files and rotation

`logging.level` accepts NLog's `trace`, `debug`, `info`/`information`, `warn`/`warning`, `error`,
`fatal` and `off`/`none` names without regard to case. Omit it or use an empty string for the
default `info` level. Miningcore rejects any other name during configuration validation, before
logging is configured.

Every file configured by `logging.logFile`, `logging.apiLogFile` or `logging.perPoolLogFile` is
rotated by Miningcore through NLog. An active file is archived before a write that would grow it
beyond 512 MiB, and no more than four archives are retained for each file target. Existing active
logs are continued across an ordinary application restart instead of being archived merely because
Miningcore started.

Configure a distinct physical path for every enabled target. In particular, do not point
`logging.apiLogFile` and `logging.logFile` at the same file because their independent writers and
archive lifecycles would compete. Set `logging.apiLogFile` to `null` when API events should flow into
the main log instead of a separate API file.

Do not apply an external `logrotate` rule using `copytruncate` to these same files. Truncating an open
file underneath NLog can leave the process writing at its previous offset and create a large sparse
file. A `postrotate` service restart avoids that offset problem but disconnects miners and resets
in-memory vardiff state, so it is not an appropriate routine rotation mechanism. Remove or disable
any old Miningcore-specific external rotation rule after deploying native rotation; continue to use
the operating system's normal rotation for unrelated service logs.

Capacity planning must include the active file plus up to four archives for every enabled target.
Enabling the main, API and per-pool files creates separate retention sets. Monitor both free bytes
and free inodes on the filesystem selected by `logging.logBaseDirectory`.

## Bitcoin-family payout precision

Bitcoin-family payouts truncate each positive miner balance to the coin template's
`payoutDecimalPlaces` before calling the wallet. The submitted amount is also the amount written to
payment history and subtracted from the miner balance, so Miningcore never requests more than the
miner is owed. Any sub-precision residual remains on the balance for a later payout.

If a Bitcoin-family template omits `payoutDecimalPlaces`, Miningcore uses four decimal places. The
bundled Litecoin and Dogecoin templates currently use that fallback even though their wallets can
accept additional decimals. Treat this value as Miningcore payout policy, not as a statement of wallet
capability. Choose an explicit value in a custom coin template only after testing the wallet and
payout workflow, and keep `minimumPayment` compatible with the chosen precision.

Truncation can leave a residual after every payment. It is carried into a later qualifying payout,
but can remain indefinitely when a miner stops before reaching the threshold again. When every
selected balance is below the configured precision, Miningcore skips wallet submission and logs the
active `payoutDecimalPlaces` value so the operator can review `minimumPayment`.

## Bitcoin direct-coinbase SOLO

The canonical `bitcoin` template defaults to direct coinbase settlement when its payment scheme is
`SOLO`. The base authorized `address.worker` username becomes the immutable miner coinbase
destination; positive `rewardRecipients` are separate direct fee/donation outputs, so Miningcore
does not hold the miner's reward first. `soloCoinbasePayout` is a strict Boolean; set it to `false`
to retain custodial Bitcoin SOLO. The default never applies to another coin or payout scheme, and
explicitly enabling it for a non-BTC template, pooled scheme, relay or merged-mining topology fails
before work is delivered. Existing databases need the additive direct-settlement migration before
using the default. Follow the complete [Bitcoin direct-SOLO guide](bitcoin-direct-solo.md); do not
infer that other Bitcoin-family coinbase layouts are compatible.

Canonical Bitcoin coinbases use `nLockTime = block height - 1` and `nSequence = 0xfffffffe` in both
custodial and direct-SOLO modes. This is valid under existing Bitcoin consensus and is forward-
compatible with BIP 54; it does not claim or signal network activation. Value-bearing outputs are
serialized first and the BIP 141 witness commitment last. The policy is deliberately limited to
the canonical `bitcoin` template so altcoin transaction framing and output order remain unchanged.
It is enabled by default. If an incompatible miner or Stratum proxy cannot process the new shape,
`bip54Coinbase: false` temporarily restores the complete earlier form: zero locktime and sequence,
with the witness commitment before value-bearing outputs. Startup logs the effective policy; upgrade
the incompatible component and remove the override after validation.

## Bitcoin-family PPS

Direct pools using an audited Bitcoin-family template may set pool-level
`paymentProcessing.payoutScheme` to `PPS`. Both the cluster and pool payment-processing switches
must be enabled. The direct examples deliberately remain `SOLO`; PPS creates a liability for every
valid share and requires an operator-funded reserve, three database migrations, retention planning
and pre-production accounting tests.

```json
"paymentProcessing": {
  "enabled": true,
  "minimumPayment": 0.001,
  "payoutScheme": "PPS",
  "ppsShareRetentionDays": 7
}
```

The snippet replaces only the selected pool's payment-processing object. Cluster-level
`paymentProcessing.shareAccountingRetentionDays` and `shareAccountingPruneBatchSize` control the
replay/evidence horizon and bounded cleanup. Read the [PPS operator guide](pps.md) before enabling
the scheme; it covers the economic contract, migrations, reserve, relay ordering, commissioning,
monitoring and recovery.

## Kaspa multi-transaction payouts

Kaspa wallet can auto-compound a large logical payout into an ordered transaction chain. Miningcore
requires the wallet to return exactly one distinct, nonblank transaction ID for every signed
transaction submitted. A null, partial, blank or duplicate identity response is financially
uncertain and stops payout processing without resetting the miner balance.

The wallet appends the recipient-facing merge transaction after its prerequisite split
transactions. Miningcore therefore stores the final returned ID as the payment-history confirmation
and payment-batch idempotency key. It retains the complete ordered ID list in success notifications
and administrative reconciliation so every prerequisite transaction remains inspectable. This
policy follows the upstream wallet's ordered
[`broadcast`](https://github.com/kaspanet/kaspad/blob/v0.12.23/cmd/kaspawallet/daemon/server/broadcast.go)
and
[`split/merge`](https://github.com/kaspanet/kaspad/blob/v0.12.23/cmd/kaspawallet/daemon/server/split_transaction.go)
implementations.

## LTC/DOGE merged mining

Both the Litecoin parent pool and Dogecoin auxiliary pool must be enabled. Each independently uses
one of `SOLO`, `PPS`, `PROP` or `PPLNS`; unsupported schemes fail before listeners open. The parent
pool contains:

```json
"mergedMining": {
  "enabled": true,
  "auxPoolId": "doge-solo",
  "addressParameter": "doge",
  "requireAuxAddress": true,
  "auxiliaryTemplatePollTimeoutMs": 500
}
```

`auxPoolId` must exactly match the Dogecoin pool `id`. `addressParameter` controls the password name;
the recommended default is `doge`. `requireAuxAddress: true` rejects miners that omit a DOGE payout
address and is mandatory whenever Dogecoin is not SOLO. The template poll timeout is milliseconds
and may be raised for a healthy but slower local daemon. Apply the three migrations and read the
[merged-mining accounting guide](merged-mining-litecoin-dogecoin.md) before enabling pooled payouts.

PPS liabilities are calculated at the accepting node and embedded in the authenticated share
envelope. Recovery therefore does not depend on payout settings that are deliberately removed by
`-rs` configuration sanitisation. `paymentProcessing.ppsShareRetentionDays` (default `7`) controls
statistical `shares` retention for each PPS pool independently of finding a block.
`paymentProcessing.shareAccountingRetentionDays` at cluster scope (default `30`) is the maximum
accepted relay/recovery replay age. Miningcore rechecks that boundary when PostgreSQL attempts to
create a new accounting receipt, so time spent in the recorder queue cannot reopen an expired
liability. Detailed evidence and receipts are physically retained for an additional one-day safety
margin and pruned in bounded batches. Choose a horizon longer than the maximum time an emergency
journal or disconnected relay can remain unreconciled.

`paymentProcessing.shareAccountingPruneBatchSize` controls the bounded rows examined or deleted
per affected table and payout cycle. Its default is `50000`, and startup accepts values from `1000`
through `100000`. Size it above the peak rows that can expire during one payment-processing
interval, including both projections when parent and auxiliary pools use PPS. A remaining-backlog
warning means the configured batch needs review if it persists after catch-up. The limit is per
pool/table, but one maintenance transaction can process that limit for every PPS pool plus the
global evidence tables. Account for the number of PPS pools before raising it so the transaction
does not become unnecessarily long or delay vacuum progress. Configure the same retention horizon
on every sender, receiver, recorder and payout owner in the topology. Evidence outside it fails
closed and must be reconciled manually; see the
[database sizing and archival procedure](database.md#share-accounting-retention-and-sizing).

Miner examples:

```text
# Vardiff/default pool difficulty
Username: YOUR_LTC_ADDRESS.rig01
Password: doge=YOUR_DOGE_ADDRESS

# Explicit starting difficulty
Username: YOUR_LTC_ADDRESS.rig01
Password: d=65536;doge=YOUR_DOGE_ADDRESS
```

The LTC address receives an accepted Litecoin parent reward; the DOGE address receives an accepted
Dogecoin auxiliary reward. They are validated independently. Read
[`merged-mining-litecoin-dogecoin.md`](merged-mining-litecoin-dogecoin.md) for daemon, persistence,
reconciliation and deployment requirements.

## Isolated Bitcoin-family regtest

Miningcore normally waits for every Bitcoin-family daemon to have at least one peer before starting
a pool. A deliberately isolated regtest daemon can opt out of that readiness check:

```json
"extra": {
  "allowPeerlessRegtest": true
}
```

The option is disabled by default and is honored only when `getblockchaininfo` reports `regtest`.
It cannot bypass the peer requirement on mainnet, testnet or an unidentified legacy daemon. Do not
enable it for production pools.

## Share recovery storage

`shareRecoveryFile` is the write-through emergency journal used after PostgreSQL share persistence
exhausts its retries. Configure an absolute path so service working-directory changes cannot make
the journal difficult to locate. Miningcore logs the resolved path when the Share Recorder starts.
Restrict the file and its parent directory to the service account because share records are
financial accounting data.

If deterministic validation rejects one accounting record in a recorder batch, Miningcore commits
valid siblings independently and writes only the rejected record to a sibling
`*.quarantine-<UTC>-<UUID>` checksum-chained evidence file before fail-stopping. The normal recovery
journal therefore remains importable without hand-editing. Never pass a quarantine file directly to
`-rs`; preserve it and reconcile the named accounting evidence, configuration and database state
manually. A quarantine write failure is treated as dual-durability failure and retains status 74.

### Ownership and path safety

Miningcore acquires an adjacent exclusive process-lifetime owner file before startup recovery checks
or import inspection. This intrinsic location prevents a different `shareRecoveryStateDirectory`
from creating an independent owner for the same journal. A second local recorder, merged-mining
relay submitter or recovery import using the same journal fails before pools start, even if it uses
different Stratum ports or reaches the parent through a directory symlink. Journal-file symlinks and
hard links are rejected; use one regular-file pathname.

Miningcore retains the physical parent-
directory identity and performs journal opens, temporary creation, publication, retirement, deletion
and Linux directory sync relative to that retained directory. Replacing a directory or retargeting
a configured parent symlink therefore cannot redirect an operation to a different directory and
fails closed before Miningcore continues. Such hostile namespace mutation can leave a temporary
file, archive, or unanchored journal in the originally retained physical directory. Preserve those
objects as forensic evidence and reconcile the journal, terminal anchor, import marker, and
PostgreSQL manifest before removing anything; do not assume that a failed operation made no durable
change.

The hidden owner must itself remain a single-name regular file: owner-file symlinks and hard links
are rejected. The owner is released only after a successful
final recorder drain; process-fatal shutdown retains it until the operating system closes the process
handle. Do not delete the `.miningcore-share-recovery-*.owner.lock` file beside `shareRecoveryFile`
while Miningcore is running.

### Atomic filesystem operations

On the supported Ubuntu 22.04, 24.04 and 26.04 Linux targets, Miningcore first uses
`renameat2(..., RENAME_NOREPLACE)` for atomic no-replacement publication and retirement. If libc does
not export that call, or the kernel/filesystem reports it unsupported, Miningcore falls back to
`linkat` followed by `unlinkat`. The link step still refuses an existing destination. A process or
machine loss between those fallback calls can leave both names linked to one inode; Miningcore's
single-link validation detects that state and fails closed for operator reconciliation. A filesystem
that supports neither primitive remains unsupported and fails the operation without overwriting an
existing entry. Retained-directory metadata is made durable with `fsync`.

Windows pins the resolved
physical directory and uses write-through child-file handles, which protects file contents and
prevents namespace redirection, but it does not claim the Linux-equivalent explicit parent-directory
`fsync` durability guarantee.

### Storage placement

For production, place the journal on a separately monitored filesystem or storage volume from
PostgreSQL data and Miningcore logs when possible. The objective is to preserve a writable failure
domain when database or log storage fills. If separate storage is unavailable, reserve capacity for
the journal and alert on both free bytes and free inodes well before exhaustion. Rotation of
Miningcore logs does not bound the journal or reserve space for it.

### Framed journal integrity

Each caught append or force-flush failure is rolled back to the file's previous length and durably
flushed. A journal's first batch is written to a force-flushed temporary file, atomically renamed to
the active path and followed by a parent-directory `fsync` on Linux, so successful first creation
includes the filename itself in the durability boundary. New journals begin with a format/version
magic line before any explanatory text. Each v2 batch records a contiguous sequence number, the
previous frame digest, record count, record-content SHA-256 and deterministic current-frame digest
in matching start/end markers. Startup, initial fallback entry and recovery import stream the
complete chain and reject duplicated, missing or reordered middle frames as well as mismatched
counts/hashes, nested or unclosed frames, records outside frames and unexpected trailing content.

Record and legacy-prefix hashes deliberately normalise physical line endings to `\n`; they protect
logical record content rather than the original newline bytes. Recovery lines above 1,048,576 characters are
rejected without first allocating the complete hostile line.

### Trusted appends and terminal anchors

After the fallback tail is trusted, append work is linear: under the process-lifetime ownership lock,
exclusive active-file handle and canonical-filename in-process writer gate,
Miningcore verifies the active file identity and expected length, hashes only the new frame, and
advances its cached sequence/digest after the force-flush succeeds. Replacing, truncating or growing
the active file outside Miningcore stops fallback rather than silently resetting that state. Each
force-flushed frame is committed with an atomically replaced sequence/digest anchor below
`shareRecoveryStateDirectory/share-recovery-terminal`. A share diverted to fallback is not
acknowledged until both files are durable. Startup, import and the first runtime append reject a
journal shorter than its anchor, including deletion of an otherwise valid final frame. A missing
anchor is accepted only for legacy/unframed and v1 journals; chained v2 journals fail closed because
that format has always required an anchor.

### Bounded queues and overflow

A bounded 65,536-share persistence queue prevents an unlimited in-memory outage backlog. If it
fills, publication transfers the share to one bounded 1,024-share emergency channel and one journal
writer; filesystem work and waiting happen after the mining admission lock is released. The writer
drains up to 250 queued shares into one chained frame and one terminal-anchor update, bounding the
queue while avoiding a force-flush pair per share during sustained saturation. A local Stratum
response waits until the frame containing its share is durable. If both bounded capacities are
exhausted, or the emergency append fails, Miningcore admits no positive response and enters the
status-74 fatal path with the complete unresolved count and pool set.

The fatal transition first acquires the exclusive publication/response gate and waits for earlier
admissions to leave it; only then does it snapshot
the unresolved registry and write exact incident evidence. This quiescent ordering excludes shares
whose PostgreSQL commit became known before the gate closed and includes every still-unresolved
share that was published before closure.

### Volatile exposure

The normal 65,536-share queue is intentionally memory-resident for throughput. A positive Stratum
response proves local accounting-pipeline admission, but an abrupt process, kernel or machine loss
can still lose acknowledged entries that had not yet reached PostgreSQL. Treat 65,536 as the maximum
configured volatile exposure, not a crash-durability promise. Graceful shutdown drains active
Stratum request handlers before closing recorder intake, then accounts for every admitted queue item.
An unresponsive handler receives at most five seconds; expiry closes the global admission gate,
marks the process failed and lets Share Recorder retain its reserved persistence/recovery window.

### Graceful shutdown

Graceful shutdown first closes share intake, disposes the subscription and completes both writers.
The queue drain does not use the normal `BackgroundService` stopping token. Share Recorder limits
its own PostgreSQL drain to 20 seconds (or the remaining portion of the 45-second host budget,
whichever is shorter), then gives bounded transaction recovery and fatal-state handling at most 15
seconds before force-flushing the complete unresolved registry to the journal. The supplied
90-second systemd timeout provides a further margin for this
recovery work and other hosted services. Shutdown succeeds only after every
admitted share reaches PostgreSQL or the journal; failure of both destinations writes the same
status-74 latch for the full backlog.

### Legacy journals

Older journals retain the legacy newline-only guarantee for their original unframed prefix and v1
frames. The first v2 frame appended to an older journal anchors the complete normalised legacy
prefix, and all later frames are chained. A pure legacy/v1 source cannot retroactively prove that a
complete frame was never duplicated before the upgrade. The independent terminal anchor detects
offline deletion of complete v2 tail frames, while incident checksums and monitoring remain
necessary for legacy history. A newline alone is not proof that an older multi-record append completed.

### Dual-target failure and service state

If PostgreSQL and the journal are both unavailable, Miningcore immediately closes a coordinated
Stratum acceptance boundary. Every pool family publishes a validated share to the accounting
pipeline before admitting its positive response. Healthy publications and synchronous response-
queue admissions take concurrent read admissions, while fail-stop takes the exclusive transition;
unrelated pools are therefore not serialized by one global monitor. Queued responses are cancelled
directly when the gate closes.

Miningcore then writes an independent fatal latch under
`shareRecoveryStateDirectory/share-recovery-fatal`, attempts the distinct
`Fatal share-recovery fallback failure` administrative notification for up to five seconds, and
exits with status 74. The latch filename is the SHA-256 of the absolute configured journal path and
its content records both that path and hash. Under the supplied systemd unit the state directory is
`/var/lib/miningcore`; outside systemd, set `shareRecoveryStateDirectory` explicitly when the
platform application-data default is unsuitable. Keep this state on service-owned storage that is
independent of the journal's expected failure domain. Container deployments should mount that state
directory on persistent storage so replacing the container cannot discard an unreconciled latch.

#### State-file validation

The sibling `share-recovery-terminal` and `share-recovery-import` directories are equally
authoritative. All three safety-state subdirectories are pre-created during startup, with every new
directory entry parent-synchronised on Linux before mining is accepted. Do not delete or edit their
path-hashed files independently. Miningcore proves that a terminal or import marker is absent only
after successfully enumerating its exact state directory. Exact state and alias inspection uses
atomic no-follow handles on supported Linux and Windows hosts. A directory, symbolic link,
unsupported file type, malformed marker, disappearing entry, or inaccessible/uncertain directory blocks startup
and the first fallback append instead of being treated as absence.

#### Interrupted import state

Recovery writes a pending import marker before opening its PostgreSQL transaction. After commit it
advances the marker through
`Committed`, `ArchiveDurable`, `AnchorRetirementAuthorised`, and `AnchorRetired`, then removes it
only after reopening and fully revalidating the retained source, atomically archiving and
directory-syncing it, revalidating the same file object, and retiring the matching anchor. Each
phase retains the validated terminal sequence and digest. Anchor absence is valid on resume only
after durable retirement authorisation, so interruption between anchor and marker removal cannot
strand or replay the committed import. Normal
startup and journal appends remain blocked while that marker exists; rerun the same recovery command
with the exact configured path to resume an interrupted retirement without replaying committed
shares. Filesystem aliases of the active journal are rejected rather than given independent state.

### Import overlap safety

Whole-file import manifests reject exact semantic replay of a complete source, but they are not a
per-share uniqueness key. Never import overlapping reviewed files such as `A` and later `A+B`, and
never combine previously imported records into a new source. Reconcile each source's provenance,
manifest hash and record count before import.

### Fatal incident evidence and acknowledgement

The supplied unit suppresses automatic restarts for exit 74. The independently stored latch blocks
every normal startup, including relay configurations. An inaccessible or uncertain state directory
also blocks startup. Notification delivery can still fail or time out; the fatal log, exit status
and latch are the authoritative signals. A later dual-target candidate failure upgrades an earlier
general shutdown to status 74, creates the latch and sends a distinct escalation alert containing
the affected candidates and exact latch path even when the first stop signal was already sent.

#### Exact-share evidence

The fixed-name fatal latch remains deliberately small. It identifies the current incident, count,
pool set, failure category and any exact-share sidecar's path and expected SHA-256. Exact records are
streamed to that sidecar only after a `detailState=hash-pending` latch is force-flushed. The same
single streaming pass serializes each share, writes it and calculates the final SHA-256; only then
does Miningcore advance the incident and latch to `detailState=complete`. A serialization or
mid-write failure therefore still leaves startup blocked without first constructing or hashing the
whole payload.

#### Incident chain

Every completed incident receives an immutable `.incident` metadata file rather than growing and
rewriting all earlier incidents. New v3 incidents
carry a monotonic sequence and the exact previous-incident digest; the fixed latch anchors the chain
tip, complete expected count, and any legacy-v2 incident set present during the upgrade. Deleting,
reordering, or substituting an anchored incident therefore makes verification and startup fail.
Legacy incidents lost before the first v3 anchor cannot be reconstructed retroactively. Preserve and
reconcile every incident file and referenced sidecar.

#### Operator acknowledgement

Never delete the fixed-name `.fatal` latch manually: retained incidents without a complete
acknowledgement anchor still block startup. After database reconciliation:

1. Run `--verify-share-recovery-state` with the service configuration.
2. Run `--acknowledge-share-recovery-state` with the same configuration.

The acknowledgement command re-verifies all evidence, durably publishes a new immutable
`.acknowledged` chain anchor, and only then removes the active latch. It preserves all incident
metadata and sidecars, is safe to rerun after interruption, and lets later incidents extend the
acknowledged chain. Deleting or changing an acknowledgement or any incident it covers makes startup
fail closed.

The verifier reads the small `.fatal`, `.incident`, and `.acknowledged` metadata through the same
restrictive, identity-checked handle. It enforces strict UTF-8, a 64-KiB total raw-byte limit and a
16-KiB per-line limit while reading, and rejects mutation or path replacement during verification.
Every later startup performs the complete sidecar count, framing and SHA-256 verification again,
including after acknowledgement. A missing, truncated or replaced sidecar therefore keeps startup
blocked with status 74 rather than trusting metadata alone.

### Legacy incident acknowledgement and locks

Acknowledging a prerelease v2-only incident set creates a durable v4 legacy-set anchor without
rewriting or deleting the original evidence. A later v3 incident extends from that preserved set.
Startup inspection and fatal-state publication are serialized across Miningcore processes with the
path-scoped `.mutation.lock` file in the state directory. The lock file is persistent state
infrastructure, not incident evidence; leave it in place. The acknowledgement command additionally
acquires the journal's native process-lifetime owner before taking the mutation lock. It therefore
cannot mutate evidence while a recorder, merged-mining submitter or importer owns the journal, even
when .NET managed file locking is disabled on Unix. If another service or recovery command owns
either boundary, the operation fails closed and reports that ownership instead of racing.

### Operator response

The normal `Share Recorder Policy Fallback` event confirms that one fallback batch was force-flushed;
it is not proof that every share throughout an outage reached the journal. Review the complete
incident log and follow the [disk-exhaustion recovery runbook](database.md#recover-after-disk-exhaustion)
before importing or restarting.

## Validate changes safely

1. Keep a known-good copy of the current configuration outside the repository.
2. Edit one logical area at a time.
3. Start Miningcore in the foreground and read every startup warning.
4. Check `/api/health-check` and `/api/pools`.
5. Connect a test miner at low risk before moving production traffic.
6. For merged mining, repeat the documented regtest and schema preflight when topology changes.

## PostgreSQL timestamp compatibility

If `persistence.postgres.enableLegacyTimestamps` is explicitly set, Miningcore applies it before
opening any database connection, including foreground and standalone payout recovery. Use `true`
for a legacy timestamp-without-time-zone schema and `false` for the current timestamptz schema.
Without an explicit setting, startup may inspect the schema, but it cannot safely change Npgsql's
process-wide timestamp mode after that connection. A detected legacy schema therefore stops with
instructions to set `enableLegacyTimestamps: true` and restart. An indeterminate schema also stops;
check the schema and explicitly select the correct mode. Detection uses only the current schema,
not an unrelated `shares` table elsewhere in the database. Both cases exit 78, so the packaged
service waits for configuration repair rather than repeatedly restarting. Do not rely on late auto-enabling.
