using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Runtime.Serialization;
using AspNetCoreRateLimit;
using Miningcore.Serialization;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Schema.Generation;
// ReSharper disable UnusedAutoPropertyAccessor.Global
// ReSharper disable PropertyCanBeMadeInitOnly.Global
// ReSharper disable ClassNeverInstantiated.Global
// ReSharper disable InconsistentNaming

namespace Miningcore.Configuration;

#region Coin Definitions

public enum CoinFamily
{
    [EnumMember(Value = "alephium")]
    Alephium,
    
    [EnumMember(Value = "beam")]
    Beam,

    [EnumMember(Value = "bitcoin")]
    Bitcoin,

    [EnumMember(Value = "conceal")]
    Conceal,
    
    [EnumMember(Value = "cryptonote")]
    Cryptonote,
    
    [EnumMember(Value = "equihash")]
    Equihash,
    
    [EnumMember(Value = "ergo")]
    Ergo,

    [EnumMember(Value = "ethereum")]
    Ethereum,
    
    [EnumMember(Value = "handshake")]
    Handshake,
        
    [EnumMember(Value = "kaspa")]
    Kaspa,

    [EnumMember(Value = "nexa")]
    Nexa,

    [EnumMember(Value = "progpow")]
    Progpow,

    [EnumMember(Value = "satoshicash")]
    Satoshicash,

    [EnumMember(Value = "warthog")]
    Warthog,

    [EnumMember(Value = "xelis")]
    Xelis,

    [EnumMember(Value = "zano")]
    Zano,

    // Append new families to preserve existing public enum numeric values.
    [EnumMember(Value = "bitcoin-blake2b")]
    BitcoinBlake2b,

    [EnumMember(Value = "pearl")]
    Pearl,

    [EnumMember(Value = "zecnero")]
    Zecnero,
}

public abstract partial class CoinTemplate
{
    /// <summary>
    /// Name
    /// </summary>
    [JsonProperty(Order = -10)]
    public string Name { get; set; }

    /// <summary>
    /// Canonical Name
    /// </summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public string CanonicalName { get; set; }

    /// <summary>
    /// Trade Symbol
    /// </summary>
    [JsonProperty(Order = -9)]
    public string Symbol { get; set; }

    /// <summary>
    /// Website
    /// </summary>
    [JsonProperty(Order = -9)]
    public string Website { get; set; }

    /// <summary>
    /// Market
    /// </summary>
    [JsonProperty(Order = -9)]
    public string Market { get; set; }


    /// <summary>
    /// Family
    /// </summary>
    [JsonConverter(typeof(StringEnumConverter), true)]
    [JsonProperty(Order = -8)]
    public CoinFamily Family { get; set; }

    /// <summary>
    /// Dictionary mapping block type to a block explorer Url
    /// Supported placeholders: $height$ and $hash$
    /// </summary>
    public Dictionary<string, string> ExplorerBlockLinks { get; set; }

    /// <summary>
    /// Block explorer URL for transactions
    /// Can be alternatively used to define the url for the default Block type
    /// Supported placeholders: $height$ and $hash$
    /// </summary>
    public string ExplorerBlockLink { get; set; }

    /// <summary>
    /// Block explorer URL for transactions
    /// Supported placeholders: {0}
    /// </summary>
    public string ExplorerTxLink { get; set; }

    /// <summary>
    /// Block explorer URL for accounts
    /// Supported placeholders: {0}
    /// </summary>
    public string ExplorerAccountLink { get; set; }

    /// <summary>
    /// Twitter Link
    /// </summary>
    [JsonProperty(Order = -9)]
    public string Twitter { get; set; }

    /// <summary>
    /// Discord Link
    /// </summary>
    [JsonProperty(Order = -9)]
    public string Discord { get; set; }

    /// <summary>
    /// Telegram Group Link
    /// </summary>
    [JsonProperty(Order = -9)]
    public string Telegram { get; set; }

    /// Github Link
    /// </summary>
    [JsonProperty(Order = -9)]
    public string Github { get; set; }

    /// <summary>
    /// Arbitrary extension data
    /// </summary>
    [JsonExtensionData]
    public IDictionary<string, object> Extra { get; set; }

    /// <summary>
    /// Coin Family associciations
    /// </summary>
    [JsonIgnore]
    public static readonly Dictionary<CoinFamily, Type> Families = new()
    {
        {CoinFamily.Alephium, typeof(AlephiumCoinTemplate)},
        {CoinFamily.Beam, typeof(BeamCoinTemplate)},
        {CoinFamily.Bitcoin, typeof(BitcoinTemplate)},
        {CoinFamily.BitcoinBlake2b, typeof(BitcoinBlake2bTemplate)},
        {CoinFamily.Pearl, typeof(PearlCoinTemplate)},
        {CoinFamily.Conceal, typeof(ConcealCoinTemplate)},
        {CoinFamily.Cryptonote, typeof(CryptonoteCoinTemplate)},
        {CoinFamily.Equihash, typeof(EquihashCoinTemplate)},
        {CoinFamily.Ergo, typeof(ErgoCoinTemplate)},
        {CoinFamily.Ethereum, typeof(EthereumCoinTemplate)},
        {CoinFamily.Handshake, typeof(BitcoinTemplate)},
        {CoinFamily.Kaspa, typeof(KaspaCoinTemplate)},
        {CoinFamily.Nexa, typeof(BitcoinTemplate)},
        {CoinFamily.Progpow, typeof(ProgpowCoinTemplate)},
        {CoinFamily.Satoshicash, typeof(BitcoinTemplate)},
        {CoinFamily.Warthog, typeof(WarthogCoinTemplate)},
        {CoinFamily.Xelis, typeof(XelisCoinTemplate)},
        {CoinFamily.Zano, typeof(ZanoCoinTemplate)},
        {CoinFamily.Zecnero, typeof(ZecneroCoinTemplate)},
    };
}

public partial class AlephiumCoinTemplate : CoinTemplate
{
}

public partial class BeamCoinTemplate : CoinTemplate
{
}

public enum BitcoinSubfamily
{
    [EnumMember(Value = "none")]
    None,

    //[EnumMember(Value = "florincoin")]
    //Florincoin,
}

public partial class BitcoinTemplate : CoinTemplate
{
    public class BitcoinNetworkParams
    {
        /// <summary>
        /// Consensus height at which Odocrypt becomes available. The Odocrypt
        /// hasher refuses pre-activation templates instead of relying on an
        /// operator-selected coin definition to imply activation.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public uint? OdoCryptActivationHeight { get; set; }

        /// <summary>
        /// Consensus Odocrypt shape-change interval, in seconds. The active
        /// schedule is network-specific and the Odocrypt hasher refuses to run
        /// when this value is absent or zero.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public uint? OdoCryptShapeChangeInterval { get; set; }

        /// <summary>
        /// First height whose consensus header uses Bitcoin BLAKE2b header-v2.
        /// This is required only by the isolated bitcoin-blake2b family.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public uint? Blake2bActivationHeight { get; set; }

        /// <summary>
        /// Consensus headline required in the activation block coinbase.
        /// Empty is valid on test networks whose daemon was configured without
        /// an activation headline.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public string Blake2bActivationHeadline { get; set; }

        /// <summary>
        /// One-off target shift applied by the daemon at activation. Miningcore
        /// records and validates this source-derived value; the daemon remains
        /// authoritative for the returned compact target.
        /// </summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public byte? Blake2bTargetShift { get; set; }

        // Explicit fixture-only -testcoinbasematuritylong=start:enforce:release.
        // Omission selects the reviewed daemon defaults; mainnet overrides are refused.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? Blake2bMaturityStart { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? Blake2bMaturityEnforce { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public int? Blake2bMaturityRelease { get; set; }

        // Explicit fixture-only -testcoinbasematuritylongexpiry=parent-MTP.
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public long? Blake2bMaturityExpiry { get; set; }

        /// <summary>
        /// Arbitrary extension data
        /// </summary>
        [JsonExtensionData]
        public IDictionary<string, object> Extra { get; set; }
    }

    [JsonProperty(Order = -7, DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(BitcoinSubfamily.None)]
    [JsonConverter(typeof(StringEnumConverter), true)]
    public BitcoinSubfamily Subfamily { get; set; }

    public JObject MerkleTreeHasher { get; set; }
    public JObject CoinbaseHasher { get; set; }
    public JObject HeaderHasher { get; set; }
    public JObject ShareHasher { get; set; }
    public JObject BlockHasher { get; set; }

    [JsonProperty("posBlockHasher")]
    public JObject PoSBlockHasher { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(1u)]
    public uint CoinbaseTxVersion { get; set; }

    /// <summary>
    /// Default transaction comment for coins that REQUIRE tx comments
    /// </summary>
    public string CoinbaseTxComment { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasPayee { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasMasterNodes { get; set; }
    
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasSmartNodes { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasBrokenSendMany { get; set; } = false;

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasFounderFee { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasFortuneReward { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasMinerFund { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasCommunityAddress { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasCoinbaseDevReward { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasCoinbaseStakingReward { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasCommunity { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasDataMining { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasDeveloper { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasRandomXSCash { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(1.0d)]
    public double ShareMultiplier { get; set; } = 1.0d;

    /// <summary>
    /// Advertise MWEB client capability. Extension serialization is driven by
    /// the daemon's returned block-template payload.
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool HasMWEB { get; set; }

    /// <summary>
    /// Use the legacy Bitcoin RPC surface when the daemon predates
    /// getblockchaininfo/getnetworkinfo.
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool RequiresLegacyDaemon { get; set; }

    /// <summary>
    /// Refuse Stratum version-rolling negotiation when block-version bits are
    /// consensus-owned by the coin.
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool DisableVersionRolling { get; set; }

    /// <summary>
    /// Source-reviewed block-version bits that miners may change through BIP310.
    /// When omitted, ordinary Bitcoin-family templates retain Miningcore's
    /// default mask.
    /// </summary>
    [JsonProperty("versionRollingMask",
        NullValueHandling = NullValueHandling.Ignore)]
    [JsonConverter(typeof(HexToIntegralTypeJsonConverter<uint?>))]
    public uint? AllowedVersionRollingMask { get; set; }

    /// <summary>
    /// Block-version bits reserved by this coin's consensus implementation.
    /// This documents and validates the boundary of AllowedVersionRollingMask.
    /// </summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    [JsonConverter(typeof(HexToIntegralTypeJsonConverter<uint?>))]
    public uint? VersionRollingConsensusMask { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    public double? HashrateMultiplier { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool CoinbaseIgnoreAuxFlags { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool IsPseudoPoS { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public JToken BlockTemplateRpcExtraParams { get; set; }

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public Dictionary<string, BitcoinNetworkParams> Networks { get; set; }

    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public int? CoinbaseMinConfimations { get; set; }

    /// <summary>
    /// Force the use of the raw public key of the specified poolAddress
    /// </summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public bool ForcePoolAddressDestinationWithPubKey { get; set; }

    /// <summary>
    /// Amount of decimals used for payouts
    /// </summary>
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
    public int? PayoutDecimalPlaces { get; set; } = 4;
}

/// <summary>
/// Typed template for the Bitcoin BLAKE2b header-v2 hard-fork chain. Keeping a
/// separate CLR type and family prevents its wire protocol from being selected
/// by canonical SHA-256d Bitcoin or another Bitcoin-derived template.
/// </summary>
public partial class BitcoinBlake2bTemplate : BitcoinTemplate
{
    public override string GetAlgorithmName() => "BLAKE2b header-v2";

    /// <summary>
    /// Immutable compatibility identifier for the reviewed header/miner wire
    /// contract. A changed upstream protocol requires a code review and a new
    /// supported identifier rather than silently inheriting this implementation.
    /// </summary>
    public string Blake2bProtocol { get; set; }
}

public enum ConcealSubfamily
{
    [EnumMember(Value = "none")]
    None,
}

public partial class ConcealCoinTemplate : CoinTemplate
{
    [JsonProperty(Order = -7, DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(ConcealSubfamily.None)]
    [JsonConverter(typeof(StringEnumConverter), true)]
    public ConcealSubfamily Subfamily { get; set; }

    /// <summary>
    /// Broader Cryptonight hash family
    /// </summary>
    [JsonConverter(typeof(StringEnumConverter), true)]
    [JsonProperty(Order = -5)]
    public CryptonightHashType Hash { get; set; }

    /// <summary>
    /// Broader Cryptonight hash variant
    /// </summary>
    [JsonProperty(Order = -4, DefaultValueHandling = DefaultValueHandling.Include)]
    public int HashVariant { get; set; }
    
    /// <summary>
    /// Blob type in order to build the correct blob from blobtemplate
    /// </summary>
    [JsonProperty(Order = -4, DefaultValueHandling = DefaultValueHandling.Include)]
    public int BlobType { get; set; }
    
    /// <summary>
    /// Conceal network hashrate = `Difficulty / DifficultyTarget`
    /// See: parameter -> DIFFICULTY_TARGET in src/CryptoNoteConfig.h
    /// </summary>
    public ulong DifficultyTarget { get; set; }
    
    /// <summary>
    /// Smallest unit for Blockreward formatting
    /// </summary>
    public decimal SmallestUnit { get; set; }

    /// <summary>
    /// Prefix of a valid address
    /// See: parameter -> CRYPTONOTE_PUBLIC_ADDRESS_BASE58_PREFIX in src/CryptoNoteConfig.h
    /// </summary>
    public ulong AddressPrefix { get; set; }

    /// <summary>
    /// Prefix of a valid testnet-address
    /// See: parameter -> CRYPTONOTE_PUBLIC_ADDRESS_BASE58_PREFIX in src/CryptoNoteConfig.h
    /// </summary>
    public ulong AddressPrefixTestnet { get; set; }

    /// <summary>
    /// Prefix of a valid integrated address
    /// See: parameter -> CRYPTONOTE_PUBLIC_ADDRESS_BASE58_PREFIX in src/CryptoNoteConfig.h
    /// </summary>
    public ulong AddressPrefixIntegrated { get; set; }

    /// <summary>
    /// Prefix of a valid integrated testnet-address
    /// See: parameter -> CRYPTONOTE_PUBLIC_ADDRESS_BASE58_PREFIX in src/CryptoNoteConfig.h
    /// </summary>
    public ulong AddressPrefixIntegratedTestnet { get; set; }

    /// <summary>
    /// Fraction of block reward, the pool really gets to keep
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(1.0d)]
    public decimal BlockrewardMultiplier { get; set; }
}

public enum CryptonoteSubfamily
{
    [EnumMember(Value = "none")]
    None,
}

public enum CryptonightHashType
{
    [EnumMember(Value = "randomx")]
    RandomX,

    [EnumMember(Value = "randomarq")]
    RandomARQ,

    [EnumMember(Value = "panthera")]
    Panthera,

    [EnumMember(Value = "randomxscash")]
    RandomXSCash,

    [EnumMember(Value = "cn0")]
    Cryptonight0,

    [EnumMember(Value = "cn1")]
    Cryptonight1,

    [EnumMember(Value = "cn2")]
    Cryptonight2,

    [EnumMember(Value = "cn-half")]
    CryptonightHalf,

    [EnumMember(Value = "cn-double")]
    CryptonightDouble,

    [EnumMember(Value = "cn-r")]
    CryptonightR,

    [EnumMember(Value = "cn-rto")]
    CryptonightRTO,

    [EnumMember(Value = "cn-rwz")]
    CryptonightRWZ,

    [EnumMember(Value = "cn-zls")]
    CryptonightZLS,

    [EnumMember(Value = "cn-ccx")]
    CryptonightCCX,

    [EnumMember(Value = "cn-gpu")]
    CryptonightGPU,

    [EnumMember(Value = "cn-fast")]
    CryptonightFast,

    [EnumMember(Value = "cn-xao")]
    CryptonightXAO,

    [EnumMember(Value = "gr")]
    Ghostrider,

    [EnumMember(Value = "mike")]
    Mike,

    [EnumMember(Value = "cn_lite0")]
    CryptonightLite0,

    [EnumMember(Value = "cn_lite1")]
    CryptonightLite1,

    [EnumMember(Value = "cn_heavy")]
    CryptonightHeavy,

    [EnumMember(Value = "cn_heavy_xhv")]
    CryptonightHeavyXHV,

    [EnumMember(Value = "cn_heavy_tube")]
    CryptonightHeavyTube,

    [EnumMember(Value = "cn_pico")]
    CryptonightPico,

    [EnumMember(Value = "argon_chukwa")]
    ArgonCHUKWA,

    [EnumMember(Value = "argon_chukwa_v2")]
    ArgonCHUKWAV2,

    [EnumMember(Value = "argon_wrkz")]
    ArgonWRKZ,

    [EnumMember(Value = "progpowz")]
    ProgPowZ,
}

public partial class CryptonoteCoinTemplate : CoinTemplate
{
    [JsonProperty(Order = -7, DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(CryptonoteSubfamily.None)]
    [JsonConverter(typeof(StringEnumConverter), true)]
    public CryptonoteSubfamily Subfamily { get; set; }

    /// <summary>
    /// Broader Cryptonight hash family
    /// </summary>
    [JsonConverter(typeof(StringEnumConverter), true)]
    [JsonProperty(Order = -5)]
    public CryptonightHashType Hash { get; set; }

    /// <summary>
    /// Broader Cryptonight hash variant
    /// </summary>
    [JsonProperty(Order = -4, DefaultValueHandling = DefaultValueHandling.Include)]
    public int HashVariant { get; set; }
    
    /// <summary>
    /// Blob type in order to build the correct blob from blobtemplate
    /// </summary>
    [JsonProperty(Order = -4, DefaultValueHandling = DefaultValueHandling.Include)]
    public int BlobType { get; set; }

    /// <summary>
    /// Smallest unit for Blockreward formatting
    /// </summary>
    public decimal SmallestUnit { get; set; }

    /// <summary>
    /// Prefix of a valid address
    /// See: namespace config -> CRYPTONOTE_PUBLIC_ADDRESS_BASE58_PREFIX in src/cryptonote_config.h
    /// </summary>
    public ulong AddressPrefix { get; set; }

    /// <summary>
    /// Sub Prefix of a valid sub address
    /// See: namespace config -> CRYPTONOTE_PUBLIC_SUBADDRESS_BASE58_PREFIX in src/cryptonote_config.h
    /// </summary>
    public ulong SubAddressPrefix { get; set; }

    /// <summary>
    /// Prefix of a valid testnet-address
    /// See: namespace config -> CRYPTONOTE_PUBLIC_ADDRESS_BASE58_PREFIX in src/cryptonote_config.h
    /// </summary>
    public ulong AddressPrefixTestnet { get; set; }

    /// <summary>
    /// Sub Prefix of a valid testnet-address
    /// See: namespace config -> CRYPTONOTE_PUBLIC_SUBADDRESS_BASE58_PREFIX in src/cryptonote_config.h
    /// </summary>
    public ulong SubAddressPrefixTestnet { get; set; }

    /// <summary>
    /// Prefix of a valid stagenet-address
    /// See: namespace config -> CRYPTONOTE_PUBLIC_ADDRESS_BASE58_PREFIX in src/cryptonote_config.h
    /// </summary>
    public ulong AddressPrefixStagenet { get; set; }

    /// <summary>
    /// Sub Prefix of a valid stagenet-address
    /// See: namespace config -> CRYPTONOTE_PUBLIC_SUBADDRESS_BASE58_PREFIX in src/cryptonote_config.h
    /// </summary>
    public ulong SubAddressPrefixStagenet { get; set; }

    /// <summary>
    /// Prefix of a valid integrated address
    /// See: namespace testnet -> CRYPTONOTE_PUBLIC_INTEGRATED_ADDRESS_BASE58_PREFIX  in src/cryptonote_config.h
    /// </summary>
    public ulong AddressPrefixIntegrated { get; set; }

    /// <summary>
    /// Prefix of a valid integrated stagenet-address
    /// See: namespace testnet -> CRYPTONOTE_PUBLIC_ADDRESS_BASE58_PREFIX in src/cryptonote_config.h
    /// </summary>
    public ulong AddressPrefixIntegratedStagenet { get; set; }

    /// <summary>
    /// Prefix of a valid integrated testnet-address
    /// See: namespace testnet -> CRYPTONOTE_PUBLIC_ADDRESS_BASE58_PREFIX in src/cryptonote_config.h
    /// </summary>
    public ulong AddressPrefixIntegratedTestnet { get; set; }

    /// <summary>
    /// Fraction of block reward, the pool really gets to keep
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(1.0d)]
    public decimal BlockrewardMultiplier { get; set; }
}

public enum EquihashSubfamily
{
    [EnumMember(Value = "none")]
    None,
}

public partial class EquihashCoinTemplate : CoinTemplate
{
    public partial class EquihashNetworkParams
    {
        public string Diff1 { get; set; }

        public int SolutionSize { get; set; } = 1344;
        public int SolutionPreambleSize { get; set; } = 3;
        public JObject Solver { get; set; }
        public string CoinbaseTxNetwork { get; set; }

        public bool PayFoundersReward { get; set; }
        public bool PayFundingStream { get; set; }

        // zencash fonder reward
        public bool vOuts { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public decimal vPercentFoundersReward { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public string vTreasuryRewardAddress { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public decimal vPercentTreasuryReward { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public string vSecureNodesRewardAddress { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public decimal percentSecureNodesReward { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public string vSuperNodesRewardAddress { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public decimal percentSuperNodesReward { get; set; }

        // zencash founder reward

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public decimal PercentFoundersReward { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public string[] FoundersRewardAddresses { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public ulong FoundersRewardSubsidySlowStartInterval { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public ulong FoundersRewardSubsidyHalvingInterval { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public decimal PercentTreasuryReward { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public ulong TreasuryRewardStartBlockHeight { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public string[] TreasuryRewardAddresses { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public double TreasuryRewardAddressChangeInterval { get; set; }

        // ZCash "Overwinter"
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public uint? OverwinterActivationHeight { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public uint? OverwinterTxVersion { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public uint? OverwinterTxVersionGroupId { get; set; }

        // ZCash "Sapling"
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public uint? SaplingActivationHeight { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public uint? SaplingTxVersion { get; set; }

        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public uint? SaplingTxVersionGroupId { get; set; }
    }

    [JsonProperty(Order = -7, DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(EquihashSubfamily.None)]
    [JsonConverter(typeof(StringEnumConverter), true)]
    public EquihashSubfamily Subfamily { get; set; }

    public Dictionary<string, EquihashNetworkParams> Networks { get; set; }
    public bool UsesZCashAddressFormat { get; set; } = true;

    /// <summary>
    /// Force use of BitcoinPayoutHandler instead of EquihashPayoutHandler
    /// </summary>
    public bool UseBitcoinPayoutHandler { get; set; }
}

public partial class ErgoCoinTemplate : CoinTemplate
{
}

public enum EthereumSubfamily
{
    [EnumMember(Value = "none")]
    None,
}

public partial class EthereumCoinTemplate : CoinTemplate
{
    [JsonProperty(Order = -7, DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(EthereumSubfamily.None)]
    [JsonConverter(typeof(StringEnumConverter), true)]
    public EthereumSubfamily Subfamily { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue("eth")]
    public string RpcMethodPrefix { get; set; } = "eth";

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(2)]
    public int MaxUncles { get; set; } = 2;
    
    /// <summary>
    /// Which hashing algorithm to use. (ethash, etchash, ubqhash or ethashb3)
    /// </summary>
    public string Ethasher { get; set; } = "ethash";
}

public partial class KaspaCoinTemplate : CoinTemplate
{
    /// <summary>
    /// Prefix of a valid mainnet address
    /// See: parameter -> Bech32PrefixKaspa in blob/master/util/address.go
    /// </summary>
    public string AddressBech32Prefix { get; set; }

    /// <summary>
    /// Prefix of a valid devnet address
    /// See: parameter -> Bech32PrefixKaspaDev in blob/master/util/address.go
    /// </summary>
    public string AddressBech32PrefixDevnet { get; set; }

    /// <summary>
    /// Prefix of a valid simnet address
    /// See: parameter -> Bech32PrefixKaspaSim in blob/master/util/address.go
    /// </summary>
    public string AddressBech32PrefixSimnet { get; set; }

    /// <summary>
    /// Prefix of a valid testnet address
    /// See: parameter -> Bech32PrefixKaspaTest in blob/master/util/address.go
    /// </summary>
    public string AddressBech32PrefixTestnet { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(1.0d)]
    public double ShareMultiplier { get; set; } = 1.0d;

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(4294967296.0d)]
    public double HashrateMultiplier { get; set; } = 4294967296.0d;
}

public partial class ProgpowCoinTemplate : BitcoinTemplate
{
    /// <summary>
    /// Which hashing algorithm to use. (kawpow or firopow)
    /// </summary>
    public string Progpower { get; set; } = "kawpow";
}

public partial class WarthogCoinTemplate : CoinTemplate
{
}

public partial class ZecneroCoinTemplate : CoinTemplate
{
}

public partial class XelisCoinTemplate : CoinTemplate
{
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(1.0d)]
    public double ShareMultiplier { get; set; } = 1.0d;
}

public enum ZanoSubfamily
{
    [EnumMember(Value = "none")]
    None,
}

public partial class ZanoCoinTemplate : CoinTemplate
{
    [JsonProperty(Order = -7, DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(ZanoSubfamily.None)]
    [JsonConverter(typeof(StringEnumConverter), true)]
    public ZanoSubfamily Subfamily { get; set; }

    /// <summary>
    /// Broader Cryptonight hash family
    /// </summary>
    [JsonConverter(typeof(StringEnumConverter), true)]
    [JsonProperty(Order = -5)]
    public CryptonightHashType Hash { get; set; }

    /// <summary>
    /// Broader Cryptonight hash variant
    /// </summary>
    [JsonProperty(Order = -4, DefaultValueHandling = DefaultValueHandling.Include)]
    public int HashVariant { get; set; }
    
    /// <summary>
    /// Blob type in order to build the correct blob from blobtemplate
    /// </summary>
    [JsonProperty(Order = -4, DefaultValueHandling = DefaultValueHandling.Include)]
    public int BlobType { get; set; }
    
    /// <summary>
    /// Conceal network hashrate = `Difficulty / DifficultyTarget`
    /// See: parameter -> DIFFICULTY_TARGET in src/currency_core/currency_config.h
    /// </summary>
    public ulong DifficultyTarget { get; set; }
    
    /// <summary>
    /// Smallest unit for Blockreward formatting
    /// </summary>
    public decimal SmallestUnit { get; set; }

    /// <summary>
    /// Prefix of a valid address
    /// See: parameter -> CURRENCY_PUBLIC_ADDRESS_BASE58_PREFIX in src/currency_core/currency_config.h
    /// </summary>
    public ulong AddressPrefix { get; set; }

    /// <summary>
    /// Prefix of a valid testnet-address
    /// See: parameter -> CURRENCY_PUBLIC_ADDRESS_BASE58_PREFIX in src/currency_core/currency_config.h
    /// </summary>
    public ulong AddressPrefixTestnet { get; set; }

    /// <summary>
    /// Prefix of a valid integrated address
    /// See: parameter -> CURRENCY_PUBLIC_INTEG_ADDRESS_BASE58_PREFIX in src/currency_core/currency_config.h
    /// </summary>
    public ulong AddressPrefixIntegrated { get; set; }

    /// <summary>
    /// Prefix of a valid integrated testnet-address
    /// See: parameter -> CURRENCY_PUBLIC_INTEG_ADDRESS_BASE58_PREFIX in src/currency_core/currency_config.h
    /// </summary>
    public ulong AddressPrefixIntegratedTestnet { get; set; }

    /// <summary>
    /// Prefix of a valid integrated address-v2
    /// See: parameter -> CURRENCY_PUBLIC_INTEG_ADDRESS_V2_BASE58_PREFIX in src/currency_core/currency_config.h
    /// </summary>
    public ulong AddressV2PrefixIntegrated { get; set; }

    /// <summary>
    /// Prefix of a valid integrated testnet-address-v2
    /// See: parameter -> CURRENCY_PUBLIC_INTEG_ADDRESS_V2_BASE58_PREFIX in src/currency_core/currency_config.h
    /// </summary>
    public ulong AddressV2PrefixIntegratedTestnet { get; set; }
    
    /// <summary>
    /// Sub Prefix of a valid auditable-address
    /// See: namespace config -> CURRENCY_PUBLIC_AUDITABLE_ADDRESS_BASE58_PREFIX in src/cryptonote_config.h
    /// </summary>
    public ulong AuditableAddressPrefix { get; set; }

    /// <summary>
    /// Sub Prefix of a valid testnet-auditable-address
    /// See: namespace config -> CURRENCY_PUBLIC_AUDITABLE_ADDRESS_BASE58_PREFIX in src/cryptonote_config.h
    /// </summary>
    public ulong AuditableAddressPrefixTestnet { get; set; }

    /// <summary>
    /// Sub Prefix of a valid integrated auditable-address
    /// See: namespace config -> CURRENCY_PUBLIC_AUDITABLE_INTEG_ADDRESS_BASE58_PREFIX in src/cryptonote_config.h
    /// </summary>
    public ulong AuditableAddressIntegratedPrefix { get; set; }

    /// <summary>
    /// Sub Prefix of a valid integrated testnet-auditable-address
    /// See: namespace config -> CURRENCY_PUBLIC_AUDITABLE_INTEG_ADDRESS_BASE58_PREFIX in src/cryptonote_config.h
    /// </summary>
    public ulong AuditableAddressIntegratedPrefixTestnet { get; set; }

    /// <summary>
    /// Fraction of block reward, the pool really gets to keep
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(1.0d)]
    public decimal BlockrewardMultiplier { get; set; }

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(1.0d)]
    public double ShareMultiplier { get; set; } = 1.0d;

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(1.0d)]
    public double? HashrateMultiplier { get; set; } = 1.0d;
}

#endregion // Coin Definitions

public enum PayoutScheme
{
    PPLNS = 1,
    PROP = 2,
    SOLO = 3,
    PPS = 4,
    PPBS = 5,
    PPLNSBF = 6,
}

public partial class ClusterLoggingConfig
{
    public string Level { get; set; }
    public bool EnableConsoleLog { get; set; }
    public bool EnableConsoleColors { get; set; }
    public string LogFile { get; set; }
    public string ApiLogFile { get; set; }
    public bool PerPoolLogFile { get; set; }
    public string LogBaseDirectory { get; set; }
    public bool GPDRCompliant { get; set; }
}

public partial class NetworkEndpointConfig
{
    public string Host { get; set; }
    public int Port { get; set; }
}

public partial class AuthenticatedNetworkEndpointConfig : NetworkEndpointConfig
{
    public string User { get; set; }
    public string Password { get; set; }
}

public class DaemonEndpointConfig : AuthenticatedNetworkEndpointConfig
{
    /// <summary>
    /// Use SSL to for RPC requests
    /// </summary>
    public bool Ssl { get; set; }

    /// <summary>
    /// Use HTTP2 protocol for RPC requests (don't use this unless your daemon(s) live behind a HTTP reverse proxy)
    /// </summary>
    public bool Http2 { get; set; }

    /// <summary>
    /// Optional endpoint category
    /// </summary>
    public string Category { get; set; }

    /// <summary>
    /// Optional request path for RPC requests
    /// </summary>
    public string HttpPath { get; set; }

    /// <summary>
    /// Arbitrary extension data
    /// </summary>
    [JsonExtensionData]
    public IDictionary<string, object> Extra { get; set; }
}

public class DatabaseConfig : AuthenticatedNetworkEndpointConfig
{
    public string Database { get; set; }
}

public class PostgresConfig : DatabaseConfig
{
    /// <summary>
    /// Explicit connection security policy. Omit legacy TLS flags when specifying this.
    /// </summary>
    [JsonConverter(typeof(PostgresSslModeConverter))]
    public PostgresSslMode? SslMode { get; set; }

    /// <summary>
    /// PEM root CA file for VerifyCA/VerifyFull. Overrides PGSSLROOTCERT.
    /// </summary>
    public string TlsRootCert { get; set; }

    /// <summary>
    /// Legacy policy: true requires encryption without server authentication;
    /// false/omitted uses opportunistic TLS. Omit when SslMode is configured.
    /// </summary>
    public bool? Tls { get; set; }

    /// <summary>
    /// Location of a client certificate to be sent to the server (.PFX or .PEM)
    /// </summary>
    public string TlsCert { get; set; }

    /// <summary>
    /// Location of a client certificate private key to be sent to the server
    /// </summary>
    public string TlsKey { get; set; }

    /// <summary>
    /// Client certificate password
    /// </summary>
    public string TlsPassword { get; set; }

    /// <summary>
    /// Legacy compatibility flag; false does not authenticate the server.
    /// Omit when SslMode is configured.
    /// </summary>
    public bool? TlsNoValidate { get; set; }

    /// <summary>
    /// Command execution timeout in seconds. Omitted/null uses 300; zero is rejected.
    /// This is not a connection timeout or a deadline for an entire transaction.
    /// </summary>
    // Schema-generation metadata only; runtime validation uses PostgresConnectionPolicy
    // through FluentValidation and the raw-JSON startup boundary.
    [Range(1, PostgresConnectionPolicy.MaximumCommandTimeoutSeconds)]
    [Description("Command timeout in seconds: 1-86400; omitted/null uses 300. Zero (unlimited) is rejected.")]
    public int? CommandTimeout { get; set; }

    /// <summary>
    /// Enable Enabling Npgsql Legacy Timestamp Behavior
    /// </summary>
    public bool? EnableLegacyTimestamps { get; set; }
}

public class TcpProxyProtocolConfig
{
    /// <summary>
    /// Enable for client IP addresses to be detected when using a load balancer with TCP proxy protocol enabled, such as HAProxy.
    /// </summary>
    public bool Enable { get; set; }

    /// <summary>
    /// Terminate connections that are not beginning with a proxy-protocol header
    /// </summary>
    public bool Mandatory { get; set; }

    /// <summary>
    /// List of IP addresses of valid proxy addresses. If absent, localhost is used
    /// </summary>
    [JSchemaGenerationProvider(typeof(NonNullStringArrayGenerationProvider))]
    public string[] ProxyAddresses { get; set; }
}

public class PoolEndpoint
{
    public string ListenAddress { get; set; }
    public string Name { get; set; }
    public double Difficulty { get; set; }
    /// <summary>Seconds to accept retired work at its issued difficulty (0–300).</summary>
    [Range(0, 300)]
    [DefaultValue(30)]
    public int DifficultyGraceSeconds { get; set; } = 30;
    public TcpProxyProtocolConfig TcpProxyProtocol { get; set; }
    public VarDiffConfig VarDiff { get; set; }

    /// <summary>
    /// Enable Transport layer security (TLS)
    /// If set to true, you must specify values for either TlsPemFile or TlsPfxFile
    /// If TlsPemFile does not include the private key, TlsKeyFile is also required
    /// </summary>
    public bool Tls { get; set; }

    /// <summary>
    /// Enable TLS sniffing
    /// Check incoming stratum connections for TLS handshake indicator and default to non-TLS if not present
    /// </summary>
    public bool TlsAuto { get; set; }

    /// <summary>
    /// PKCS certificate file
    /// </summary>
    public string TlsPfxFile { get; set; }

    /// <summary>
    /// Certificate file password
    /// </summary>
    public string TlsPfxPassword { get; set; }
}

public partial class VarDiffConfig
{
    /// <summary>
    /// Minimum difficulty
    /// </summary>
    public double MinDiff { get; set; }

    /// <summary>
    /// Network difficulty will be used if it is lower than this
    /// </summary>
    public double? MaxDiff { get; set; }

    /// <summary>
    /// Do not alter difficulty by more than this during a single retarget in either direction
    /// </summary>
    public double? MaxDelta { get; set; }

    /// <summary>
    /// Try to get 1 share per this many seconds
    /// </summary>
    public double TargetTime { get; set; }

    /// <summary>
    /// Check to see if we should retarget every this many seconds
    /// </summary>
    public double RetargetTime { get; set; }

    /// <summary>
    /// Allow submission frequency to diverge this much (%) from target time without triggering a retarget
    /// </summary>
    public double VariancePercent { get; set; }
}

public enum BanManagerKind
{
    Integrated = 1,
    IpTables
}

public class ClusterBanningConfig
{
    public BanManagerKind? Manager { get; set; }

    /// <summary>
    /// Ban clients sending non-json or invalid json
    /// </summary>
    public bool? BanOnJunkReceive { get; set; }

    /// <summary>
    /// Ban miners for crossing invalid share threshold
    /// </summary>
    public bool? BanOnInvalidShares { get; set; }

    /// <summary>
    /// Ban clients sending invalid logins
    /// </summary>
    public bool? BanOnLoginFailure { get; set; }
}

public partial class PoolShareBasedBanningConfig
{
    public bool Enabled { get; set; }
    public int CheckThreshold { get; set; } // Check stats when this many shares have been submitted
    public double InvalidPercent { get; set; } // What percent of invalid shares triggers ban
    public int Time { get; set; } // How many seconds to ban worker for
    public double? MinerEffortPercent { get; set; } // What percent of effort triggers ban
    public int? MinerEffortTime { get; set; } // How many seconds to ban worker for
}

public partial class PoolPaymentProcessingConfig
{
    public bool Enabled { get; set; }
    public decimal MinimumPayment { get; set; } // in pool-base-currency (ie. Bitcoin, not Satoshis)
    public PayoutScheme PayoutScheme { get; set; }
    public JToken PayoutSchemeConfig { get; set; }

    // Explicit UTC cutover, matching the immutable database transition. Null keeps legacy arithmetic.
    public DateTime? PpsBinary64Activation { get; set; }

    /// <summary>
    /// Time-based statistical-share retention for PPS pools. PPS liabilities are journaled at
    /// acceptance and do not depend on finding a block, so cleanup must not depend on pool luck.
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(7)]
    public int PpsShareRetentionDays { get; set; } = 7;

    /// <summary>
    /// Arbitrary extension data
    /// </summary>
    [JsonExtensionData]
    public IDictionary<string, object> Extra { get; set; }
}

public partial class ClusterPaymentProcessingConfig
{
    public bool Enabled { get; set; }

    /// <summary>
    /// Restart-only pause of the entire payout processor, including reconciliation and retention.
    /// Mining-side accounting remains enabled. Does not acquire or clear payout ownership.
    /// </summary>
    [DefaultValue(false)]
    public bool Paused { get; set; }

    public int Interval { get; set; }

    /// <summary>
    /// Maximum rows examined or removed from each share-accounting table by one payout-manager
    /// retention pass. Keep this bounded to limit transaction size while sizing it above the
    /// number of records that can expire during one payment-processing interval.
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(50_000)]
    public int ShareAccountingPruneBatchSize { get; set; } = 50_000;

    /// <summary>
    /// Maximum supported relay/recovery replay age for share-accounting evidence. Older records
    /// fail closed and may be pruned by the payout-manager maintenance pass after optional
    /// operator archival.
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(30)]
    public int ShareAccountingRetentionDays { get; set; } = 30;

    /// <summary>
    /// Indentifier used in coinbase transactions to identify the pool
    /// </summary>
    public string CoinbaseString  { get; set; }
}

public partial class PersistenceConfig
{
    public PostgresConfig Postgres { get; set; }
}

public class RewardRecipient
{
    public string Address { get; set; }
    public decimal Percentage { get; set; }

    /// <summary>
    /// Optional recipient type
    /// </summary>
    public string Type { get; set; }
}

public partial class EmailSenderConfig : AuthenticatedNetworkEndpointConfig
{
    /// <summary>Required SMTP transport policy: startTls, implicitTls, or localPlaintext.</summary>
    [JsonConverter(typeof(SmtpTlsModeConverter))]
    public SmtpTlsMode? TlsMode { get; set; }
    public string FromAddress { get; set; }
    public string FromName { get; set; }

    // These configuration fields are scalar or immutable strings. Copy inherited
    // fields as well so policy validation and delivery use the same values.
    internal EmailSenderConfig Snapshot() => (EmailSenderConfig) MemberwiseClone();
}

public class PushoverConfig
{
    [Description("Enable Pushover delivery when notifications.admin.enabled is true; requires nonblank user and token.")]
    public bool Enabled { get; set; }
    public string User { get; set; }
    public string Token { get; set; }
}

public partial class AdminNotifications
{
    [Description("Authoritative switch for administrative email and Pushover notifications, including critical alerts.")]
    public bool Enabled { get; set; }
    [Description("Nonblank address enables email delivery when admin.enabled is true; requires notifications.email. Blank disables email when Pushover is enabled.")]
    public string EmailAddress { get; set; }
    public bool NotifyBlockFound { get; set; }
    public bool NotifyPaymentSuccess { get; set; }
}

public partial class NotificationsConfig
{
    [Description("Deprecated compatibility field: ignored for activation and validation. Use admin.enabled and the email recipient or pushover.enabled.")]
    public bool Enabled { get; set; }

    public EmailSenderConfig Email { get; set; }
    public PushoverConfig Pushover { get; set; }
    public AdminNotifications Admin { get; set; }
}

public class ApiRateLimitConfig
{
    public bool Disabled { get; set; }

    public RateLimitRule[] Rules { get; set; }
    [JSchemaGenerationProvider(typeof(NonNullStringArrayGenerationProvider))]
    public string[] IpWhitelist { get; set; }
}

public class ApiTlsConfig
{
    public bool Enabled { get; set; }
    public string TlsPfxFile { get; set; }
    public string TlsPfxPassword { get; set; }
}


public partial class ApiConfig
{
    public const int DefaultPort = 4000;

    public bool Enabled { get; set; }
    public string ListenAddress { get; set; }

    /// <summary>
    /// Public REST API and WebSocket listener port.
    /// </summary>
    [DefaultValue(DefaultPort)]
    public int Port { get; set; } = DefaultPort;

    public ApiTlsConfig Tls { get; set; }

    public ApiRateLimitConfig RateLimiting { get; set; }

    /// <summary>
    /// Dedicated port for administrative APIs. When omitted, administrative
    /// routes remain on Port for backwards compatibility.
    /// </summary>
    public int? AdminPort { get; set; }

    /// <summary>
    /// Dedicated port for the Prometheus-compatible /metrics endpoint. When
    /// omitted, metrics remain on Port for backwards compatibility.
    /// </summary>
    public int? MetricsPort { get; set; }

    /// <summary>
    /// Restricts access to the admin API to these IP addresses
    /// If this list null or empty, the default is 127.0.0.1
    /// </summary>
    [JSchemaGenerationProvider(typeof(NonNullStringArrayGenerationProvider))]
    public string[] AdminIpWhitelist { get; set; }

    /// <summary>
    /// Restricts access to the /metrics endpoint to these IP addresses
    /// If this list null or empty, the default is 127.0.0.1
    /// </summary>
    [JSchemaGenerationProvider(typeof(NonNullStringArrayGenerationProvider))]
    public string[] MetricsIpWhitelist { get; set; }

    /// <summary>
    /// Enable serialization of null values in API responses
    /// </summary>
    public bool LegacyNullValueHandling { get; set; }
}

public class ZmqPubSubEndpointConfig
{
    public string Url { get; set; }
    public string Topic { get; set; }

    // Curve Transport Layer Security Encryption key shared by client and server
    public string SharedEncryptionKey { get; set; }
}

public class ShareRelayEndpointConfig
{
    public string Url { get; set; }

    /// <summary>
    /// Curve Transport Layer Security Encryption key shared by client and server
    /// </summary>
    public string SharedEncryptionKey { get; set; }
}

public class ShareRelayConfig
{
    public string PublishUrl { get; set; }

    /// <summary>
    /// If set to true, the relay will "Connect" to the url, rather than "Bind" it
    /// </summary>
    public bool Connect { get; set; }

    // Curve Transport Layer Security Encryption key shared by client and server
    public string SharedEncryptionKey { get; set; }
}

public class Statistics
{
    /// <summary>
    /// Statistics update interval in seconds
    /// </summary>
    public int? UpdateInterval { get; set; }

    /// <summary>
    /// Time window of shares to take into account when calculating - in minutes
    /// </summary>
    public int? HashrateCalculationWindow { get; set; }

    /// <summary>
    /// Stats cleanup interval in hours
    /// </summary>
    public int? GcInterval { get; set; }

    /// <summary>
    /// Time window in days of stats to discard when cleaning up periodically
    /// </summary>
    public int? CleanupDays { get; set; }

}

public class NicehashClusterConfig
{
    /// <summary>
    /// If set to true, the Nicehash service will be started
    /// </summary>
    public bool EnableAutoDiff { get; set; }
}

public class ClusterMemoryConfig
{
    /// <summary>
    /// RecyclableMemoryStream MaximumFreeSmallPoolBytes
    /// WARNING: Don't use this if you don't know what you are doing
    /// </summary>
    public int? RmsmMaximumFreeSmallPoolBytes { get; set; }

    /// <summary>
    /// RecyclableMemoryStream MaximumFreeLargePoolBytes
    /// WARNING: Don't use this if you don't know what you are doing
    /// </summary>
    public int? RmsmMaximumFreeLargePoolBytes { get; set; }
}

public partial class PoolConfig
{
    /// <summary>
    /// unique id
    /// </summary>
    [Required]
    public string Id { get; set; }

    /// <summary>
    /// Coin template reference
    /// </summary>
    [Required]
    public string Coin { get; set; }

    public bool Enabled { get; set; }

    [Required]
    public Dictionary<int, PoolEndpoint> Ports { get; set; }

    [Required]
    public DaemonEndpointConfig[] Daemons { get; set; }

    public PoolPaymentProcessingConfig PaymentProcessing { get; set; }
    public PoolShareBasedBanningConfig Banning { get; set; }
    public StratumAdmissionConfig ConnectionAdmission { get; set; }
    public RewardRecipient[] RewardRecipients { get; set; } = Array.Empty<RewardRecipient>();
    public string Address { get; set; }
    public string PubKey { get; set; }  // POS coins only
    public int ClientConnectionTimeout { get; set; }
    public int JobRebroadcastTimeout { get; set; }
    public int BlockRefreshInterval { get; set; }

    /// <summary>
    /// If true, internal stratum ports are not initialized
    /// </summary>
    public bool? EnableInternalStratum { get; set; }

    /// <summary>
    /// Don't let the name fool you, "ASIC BOOST" is just the most annoying decision ever made.
    /// Probably under the stupid incentives from NiceHack (NiceHash), some ASIC manufacturers and all their IDIOT partners in crime.
    /// They literally came up with the STUPID idea of breaking the JSON-RPC standards by sending the "error" field even when there is no error, IDIOTS!!!
    /// If true, stratum answer will always have the field "error" present in all JSON-RPC responses
    /// Default: False
    /// </summary>
    public bool? EnableAsicBoost { get; set; }

    /// <summary>
    /// Interval in seconds for performing sweeps over connected miners operating on a too high diff to submit shares and adjust varDiff down
    /// </summary>
    public int? VardiffIdleSweepInterval { get; set; }

    /// <summary>
    /// Arbitrary extension data
    /// </summary>
    [JsonExtensionData]
    public IDictionary<string, object> Extra { get; set; }
}

public partial class ClusterConfig
{
    /// <summary>
    /// cluster instance id (only used in clustering setups)
    /// </summary>
    public byte? InstanceId { get; set; }

    /// <summary>
    /// One or more files containing coin definitions
    /// </summary>
    [JSchemaGenerationProvider(typeof(NonNullStringArrayGenerationProvider))]
    public string[] CoinTemplates { get; set; }

    public string ClusterName { get; set; }
    public ClusterLoggingConfig Logging { get; set; }
    public ClusterBanningConfig Banning { get; set; }
    public PersistenceConfig Persistence { get; set; }
    public ClusterPaymentProcessingConfig PaymentProcessing { get; set; }
    public NotificationsConfig Notifications { get; set; }
    public ApiConfig Api { get; set; }
    public Statistics Statistics { get; set; }
    public NicehashClusterConfig Nicehash { get; set; }
    public ClusterMemoryConfig Memory { get; set; }

    /// <summary>
    /// If this is enabled, shares are not written to the database
    /// but published on the specified ZeroMQ Url and using the
    /// poolid as topic
    /// </summary>
    public ShareRelayConfig ShareRelay { get; set; }

    /// <summary>
    /// External relays to monitor for shares (see option above)
    /// </summary>
    public ShareRelayEndpointConfig[] ShareRelays { get; set; }

    /// <summary>
    /// Maximum parallelism of Equihash solver
    /// Increasing this value by one, increases pool peak memory consumption by 1 GB
    /// </summary>
    public int? EquihashMaxThreads { get; set; }

    /// <summary>
    /// Cryptonight maximum parallelism
    /// </summary>
    public int? CryptonightMaxThreads { get; set; }

    [Description("Write-through emergency share journal. In production use an absolute path on separately monitored or reserved storage when possible.")]
    public string ShareRecoveryFile { get; set; }

    [Description("Independent service-owned directory for persistent share-recovery fatal latches, journal terminal anchors, and recovery-import retirement markers. Defaults to systemd StateDirectory or the platform application-data directory.")]
    public string ShareRecoveryStateDirectory { get; set; }

    [Required]
    public PoolConfig[] Pools { get; set; }
}
