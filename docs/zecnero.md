# Zecnero (ZMR)

Coin family `zecnero`, coin `zecnero` in `coins.json`. Proof of work `rx/zecnero2`:
RandomX v2.0.1 under the Zecnero Argon2 salt, the value compared with the target being
`BLAKE2b-256(input || hash)`. Native library `librandomxzecnero.so`, built from
`gitlab.com/zecnero/randomx-zecnero` at a pinned revision.

## What the pool talks to

| Program | Daemon entry | Calls |
|---|---|---|
| `zecnerod` (node, no wallet) | no category, no credentials | `getblocktemplate`, `submitblock`, `getblockchaininfo`, `getblockhash`, `getblock`, `getblockcount`, `getblocksubsidy`, `getpeerinfo`, `getnetworksolps`, `z_validateaddress` |
| `zecnero-wallet serve` | category `wallet`, the service's bearer token as `password` | `getinfo`, `validate_address`, `shield`, `send`, `tx_status` |

`zecnerod` has no fixed RPC credentials: its RPC is reached with `enable_cookie_auth = false`
and must be reachable by the pool host only. The wallet service can spend the pool's funds:
same restriction, and its token is a secret.

```json
{
  "id": "zmr-pplns",
  "coin": "zecnero",
  "address": "nu1... (a unified address of the pool's wallet)",
  "blockRefreshInterval": 1000,
  "daemons": [
    { "host": "192.168.0.40", "port": 8732 },
    { "host": "192.168.0.40", "port": 8735, "category": "wallet", "password": "<token>" }
  ],
  "paymentProcessing": { "enabled": true, "minimumPayment": 0.1, "payoutScheme": "PPLNS",
    "payoutSchemeConfig": { "factor": 2.0 }, "minimumConfirmations": 30 }
}
```

Pool settings: `randomXRealm` (defaults to the pool id), `randomXVMCount` (default 1; a
light-mode RandomX machine holds 256 MiB per key). `templateUpdateMinInterval` (seconds,
default 20; see Mining).

## Mining

- Work is cut from the node's template, checked against itself (merkle root, target, size).
  The coinbase is the node's own, founder output included: every block pays the node's
  `miner_address`, which must be the mining address of the pool's wallet.
- Miners speak the CryptoNote stratum dialect (XMRig: `login`, `job`, `submit`,
  `keepalived`). The login is a unified address (`nu1…`), optionally followed by
  `.worker`. It is checked with the node, and with the wallet service when one is
  configured.
- New work is sent at once when the tip changes. On the same tip it is sent only when the
  set of transactions of the template changed, and at most once every
  `templateUpdateMinInterval` seconds (default 20; 0: as soon as the set changes). The node
  returns the mempool transactions in a random order (ZIP-317 block production), so the
  merkle root and `curtime` differ between two polls of the same work: they are not read
  as a change. Work stays valid for as long as its tip does.
- A share's commitment is recomputed; one block is submitted per tip.
- Only `rx/zecnero2` templates are served.

## Payouts

- A block is credited at `minimumConfirmations` (default 30, never under 21: the node never
  disconnects more than 20 blocks). Its reward is what the coinbase pays apart from the
  founder stream.
- Coinbase can only be shielded 100 blocks after it was mined. Miners are paid from what
  the wallet can already spend; with nothing to spend a payment waits, and nothing is debited.
- Each cycle: `shield`, then `send` in batches of 50, one request id per batch.
- A batch is written to `<state directory>/zecnero-payouts-<pool id>.json` before the
  wallet is asked. Balances are debited when its transaction is final (21 confirmations).
  No answer: the same request id is asked again, which never builds a second transaction.
  `rejected` or `expired`: the balances stay due and are paid under a new id.
- The ledger file is part of the pool's accounting: back it up with the database, and never
  delete it while it lists a batch.

### Who pays the transaction fees

By default the pool's wallet pays them: the fee of every payment transaction and the fee of
every shielding transaction. The wallet then needs more than what it owes; with a pool fee
of 0 % it holds exactly what it owes and the last payments are refused (`InsufficientFunds`).

`"minersPayTxFees": true` in `paymentProcessing` makes the miners pay them:

- What is charged: the real fee of the payment transaction, and the real fees of the
  shielding transactions made since the previous payment of that pool.
- How it is split: between the payments of the transaction, in proportion to the balance
  each one settles (rounded down; the units left go to the largest balances).
- The wallet has no fee-subtracting send and only tells a fee once the transaction is
  built. The amounts sent are worked out from the expected fee (ZIP-317: 5,000 per action,
  one action per payment and one for the change, at least two). When the wallet answers
  `InsufficientFunds`, the batch is asked once more with the largest fee the wallet ever
  pays (0.01 ZMR).
- When the transaction is final each miner is debited what it received plus its share of
  what was really paid. A fee lower than expected stays in the miners' balances; a fee
  higher than expected is carried to the next batch.
- Fees the wallet has paid and no miner has been charged yet are kept as `CarriedFees` in
  the ledger file, written with the batches. The file is now an object (`Batches`,
  `CarriedFees`); a file of the earlier format (the list of batches) is read as it is. An
  earlier Miningcore cannot read the new format and stops its payouts on it.
- The payment recorded for a miner is what left its balance: the amount received plus its
  share of the fees.

Limits: the pools of a coin share one wallet, and the shielding fees are charged to the
miners of the pool whose cycle did the shielding; a shield whose answer is lost is not
charged; a balance the fees would reach is not paid (the batch waits).

## Tried

Regtest with Mainnet's rules (zecnerod 1.0.0, zecnero-wallet 0.4.2, xmrig-zecnero
6.26.0-zmr), 2026-12-13: shares, blocks accepted by the node, orphan classification,
credit at 21, deferral on insufficient funds, one payment debited once final.

Miners paying the fees, same Regtest, 2026-12-18 (two pools, pool fee 0 %, a wallet that
held more than it owed): the wallet's answers carry `fee` for `send` and `shield`; 0.00015
for two payments and 0.0001 for one, as expected; three shields (0.0003, 0.0002, 0.00165)
charged with the next payment's 0.00015 to its two miners, 131,429 and 98,571 units for
balances of 6.25015 and 4.68764981; a batch built while that one was in flight charged only
its own fee; what the miners' wallet received (20.31062613) plus the fees charged
(0.00232368) is what was debited (20.31294981); a batch of the earlier format settled as it
was. Unit-tested only, against a stand-in: a wallet holding exactly what it owes, the
second request at the largest fee, a fee lower or higher than expected, `rejected` and
`expired`, a wallet that tells no fee.

Not tried: a real network difficulty, the RandomX key change at block 2,113, the Testnet,
Mainnet, `rejected` and `expired` against a real wallet (unit-tested against a stand-in).
