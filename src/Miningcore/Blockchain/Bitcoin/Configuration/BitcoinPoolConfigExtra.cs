using Miningcore.Configuration;
using Newtonsoft.Json.Linq;

namespace Miningcore.Blockchain.Bitcoin.Configuration;

public class BitcoinPoolConfigExtra
{
    /// <summary>
    /// Minimum confirmations required before a mined block is credited.
    /// </summary>
    public int? MinimumConfirmations { get; set; }

    /// <summary>
    /// XtraPool: credit a mined block once it has <see cref="MinimumConfirmations"/>
    /// confirmations even while the wallet still reports its coinbase as immature.
    /// Miners are then paid from funds the pool wallet can already spend; the operator
    /// carries the loss if such a block is orphaned after it was credited.
    /// Default: false - a block is only credited once its coinbase has matured.
    /// </summary>
    public bool CreditImmatureRewards { get; set; } = false;

    public BitcoinAddressType AddressType { get; set; } = BitcoinAddressType.Legacy;

    public string BechPrefix { get; set; } = "bc";

    /// <summary>
    /// Maximum number of tracked jobs.
    /// Default: 12 - you should increase this value if your blockrefreshinterval is higher than 300ms
    /// </summary>
    public int? MaxActiveJobs { get; set; }

    /// <summary>
    /// Set to true to limit RPC commands to old Bitcoin command set
    /// </summary>
    public bool? HasLegacyDaemon { get; set; }

    /// <summary>
    /// Set to true to fall back to multiple sendtoaddress RPC calls for payments
    /// </summary>
    public bool HasBrokenSendMany { get; set; } = false;

    /// <summary>
    /// Allow an isolated Bitcoin-family regtest daemon to start without peers.
    /// Ignored unless getblockchaininfo reports the regtest chain.
    /// </summary>
    public bool AllowPeerlessRegtest { get; set; } = false;

    /// <summary>
    /// Arbitrary string appended at end of coinbase tx
    /// Overrides property of same name from BitcoinTemplate
    /// </summary>
    public string CoinbaseTxComment { get; set; }

    /// <summary>
    /// Blocktemplate stream published via ZMQ
    /// </summary>
    public ZmqPubSubEndpointConfig BtStream { get; set; }

    /// <summary>
    /// Custom Arguments for getblocktemplate RPC
    /// </summary>
    public JToken GBTArgs { get; set; }

    /// <summary>
    /// Pay canonical Bitcoin SOLO rewards directly in the accepted block's
    /// coinbase transaction. Enabled by default for canonical Bitcoin SOLO
    /// pools. Set to false to retain custodial settlement.
    /// </summary>
    public bool? SoloCoinbasePayout { get; set; }

    /// <summary>
    /// Emit the BIP 54-forward-compatible locktime/sequence fields and
    /// value-first witness-output layout for the canonical Bitcoin template.
    /// Enabled by default. Set to false only as a temporary compatibility
    /// fallback for an incompatible miner or proxy.
    /// </summary>
    public bool? Bip54Coinbase { get; set; }
}
