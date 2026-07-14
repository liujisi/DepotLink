using System;
using System.Collections.Generic;
using DepotLink.Api;
using DepotLink.Domain;

namespace DepotLink.UI
{
    public sealed class ManagementViewModel
    {
        private const double MarketInterestEpsilon = 1e-9;
        private const double BalanceSampleIntervalSeconds = 3.0;
        private static readonly IReadOnlyList<SoiRow> EmptySois = new List<SoiRow>().AsReadOnly();
        private static readonly IReadOnlyList<TerminalRow> EmptyTerminals = new List<TerminalRow>().AsReadOnly();
        private readonly IDepotLinkService service;
        private readonly IUiPresentationResolver resolver;
        private readonly HashSet<string> expandedSois = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<TerminalHandle, Dictionary<string, BalanceSample>> balanceSamples =
            new Dictionary<TerminalHandle, Dictionary<string, BalanceSample>>();
        private readonly Dictionary<TerminalHandle, Dictionary<string, int>> resourceOrder =
            new Dictionary<TerminalHandle, Dictionary<string, int>>();
        private DepotLinkSnapshot snapshot;
        private bool initialized;
        private bool panelSessionActive;

        public ManagementViewModel(IDepotLinkService service, IUiPresentationResolver resolver = null)
        {
            this.service = service ?? throw new ArgumentNullException(nameof(service));
            this.resolver = resolver ?? new RawUiPresentationResolver();
            Sois = EmptySois;
            SelectedTerminalRows = EmptyTerminals;
            Page = ManagementPage.Global;
        }

        public ManagementPage Page { get; private set; }
        public IReadOnlyList<SoiRow> Sois { get; private set; }
        public IReadOnlyList<TerminalRow> SelectedTerminalRows { get; private set; }
        public TerminalHandle? SelectedTerminal { get; private set; }
        public string SelectedResourceName { get; private set; }
        public string LastErrorCode { get; private set; }
        public DepotLinkSnapshot Snapshot => snapshot;
        public double UniversalTime => snapshot == null ? 0.0 : snapshot.UniversalTime;
        public RuntimeStatusSnapshot RuntimeStatus => snapshot == null ? null : snapshot.RuntimeStatus;
        public string RuntimeStatusText { get; private set; }
        public bool MutationsEnabled => RuntimeStatus != null && RuntimeStatus.MutationsEnabled;
        public IReadOnlyCollection<string> ExpandedSois => expandedSois;

        public TerminalRow SelectedTerminalRow
        {
            get
            {
                if (!SelectedTerminal.HasValue) return null;
                for (int i = 0; i < SelectedTerminalRows.Count; i++)
                    if (SelectedTerminalRows[i].Handle.Equals(SelectedTerminal.Value)) return SelectedTerminalRows[i];
                return null;
            }
        }

        public ResourceRow SelectedResource
        {
            get
            {
                TerminalRow terminal = SelectedTerminalRow;
                if (terminal == null || string.IsNullOrEmpty(SelectedResourceName)) return null;
                for (int i = 0; i < terminal.Resources.Count; i++)
                    if (string.Equals(terminal.Resources[i].ResourceName, SelectedResourceName, StringComparison.Ordinal)) return terminal.Resources[i];
                return null;
            }
        }

        public void BeginPanelSession()
        {
            if (panelSessionActive) return;
            panelSessionActive = true;
            balanceSamples.Clear();
            resourceOrder.Clear();
        }

        public void EndPanelSession()
        {
            panelSessionActive = false;
            balanceSamples.Clear();
            resourceOrder.Clear();
        }

        public void Refresh(string ignoredCurrentBodyName = null, double? realtimeSeconds = null)
        {
            try
            {
                service.FlushToNow();
                DepotLinkSnapshot next = service.GetSnapshot();
                if (next == null)
                {
                    LastErrorCode = "snapshot-unavailable";
                    return;
                }

                UpdateBalanceSamples(next, realtimeSeconds);
                Dictionary<string, List<MarketInterestEntry>> market = BuildMarketInterest(next);
                Projection projection = Project(next, next.RuntimeStatus == null ? 0.0 : next.RuntimeStatus.ElapsedUt, market);
                snapshot = next;
                RuntimeStatusText = resolver.RuntimeStatus(next.RuntimeStatus.AdapterState, next.RuntimeStatus.AdapterStatusCode);
                Sois = projection.Sois;
                ApplySelectionAfterRefresh(projection.AllTerminals);
                LastErrorCode = null;
                initialized = true;
            }
            catch (Exception)
            {
                LastErrorCode = "snapshot-unavailable";
            }
        }

        public bool ToggleSoi(string bodyName)
        {
            SoiRow soi = FindSoi(bodyName);
            if (soi == null) return false;
            if (!expandedSois.Add(bodyName)) expandedSois.Remove(bodyName);
            return true;
        }

        public bool IsSoiExpanded(string bodyName)
        {
            return bodyName != null && expandedSois.Contains(bodyName);
        }

        public bool OpenTerminal(TerminalHandle terminal)
        {
            TerminalRow row = FindTerminal(terminal);
            if (row == null) return false;
            SelectedTerminal = row.Handle;
            SelectedResourceName = null;
            SelectedTerminalRows = new List<TerminalRow> { row }.AsReadOnly();
            Page = ManagementPage.Terminal;
            return true;
        }

        public bool OpenResourceSettings(string resourceName)
        {
            if (SelectedTerminalRow == null || string.IsNullOrEmpty(resourceName)) return false;
            ResourceRow row = FindResource(SelectedTerminalRow, resourceName);
            if (row == null || !row.HasRole) return false;
            SelectedResourceName = row.ResourceName;
            Page = ManagementPage.ResourceSettings;
            return true;
        }

        public void NavigateGlobal()
        {
            Page = ManagementPage.Global;
            SelectedTerminal = null;
            SelectedResourceName = null;
            SelectedTerminalRows = EmptyTerminals;
        }

        public void NavigateUp()
        {
            switch (Page)
            {
                case ManagementPage.ResourceSettings:
                    Page = ManagementPage.Terminal;
                    SelectedResourceName = null;
                    break;
                case ManagementPage.Terminal:
                    NavigateGlobal();
                    break;
            }
        }

        public ValidationResult ApplyResourceRole(TerminalHandle terminal, string resourceName, ResourceRole role)
        {
            ResourceRow resource = FindResource(terminal, resourceName);
            if (resource == null || !resource.IsActionable)
            {
                LastErrorCode = "resource-not-eligible";
                return ValidationResult.Fail(LastErrorCode);
            }

            if (resource.Role.HasValue && resource.Role.Value == role)
                return ClearResourcePolicy(terminal, resource.ResourceName);
            return SetResourcePolicy(terminal, resource.ResourceName, role, ResourcePolicy.DefaultTargetPercent(role), ResourcePolicy.DefaultMarginPercent);
        }

        public ValidationResult SetResourcePolicy(TerminalHandle terminal, string resourceName, ResourceRole role, double targetPercent)
        {
            return SetResourcePolicy(terminal, resourceName, role, targetPercent, ResourcePolicy.DefaultMarginPercent);
        }

        public ValidationResult SetResourcePolicy(TerminalHandle terminal, string resourceName, ResourceRole role, double targetPercent, double marginPercent)
        {
            if (!MutationsEnabled) return MutationDisabled();
            string exactName = resourceName == null ? string.Empty : resourceName.Trim();
            if (exactName.Length == 0)
            {
                LastErrorCode = "resource-name-required";
                return ValidationResult.Fail(LastErrorCode);
            }
            if (!Enum.IsDefined(typeof(ResourceRole), role))
            {
                LastErrorCode = "invalid-resource-role";
                return ValidationResult.Fail(LastErrorCode);
            }
            double normalized = NormalizeTargetPercent(targetPercent);
            double normalizedMargin = NormalizeMarginPercent(marginPercent);
            return RunCommand(() => service.SetResourcePolicy(terminal, new ResourcePolicyUpdate(exactName, role, normalized, normalizedMargin)));
        }

        public ValidationResult ClearResourcePolicy(TerminalHandle terminal, string resourceName)
        {
            if (!MutationsEnabled) return MutationDisabled();
            string exactName = resourceName == null ? string.Empty : resourceName.Trim();
            if (exactName.Length == 0)
            {
                LastErrorCode = "resource-name-required";
                return ValidationResult.Fail(LastErrorCode);
            }
            return RunCommand(() => service.ClearResourcePolicy(terminal, exactName));
        }

        public static double NormalizeTargetPercent(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return 0.0;
            return Math.Max(0.0, Math.Min(1.0, Math.Round(value * 100.0, MidpointRounding.AwayFromZero) / 100.0));
        }

        public static double NormalizeMarginPercent(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return ResourcePolicy.DefaultMarginPercent;
            return Math.Max(0.0, Math.Min(1.0, Math.Round(value * 100.0, MidpointRounding.AwayFromZero) / 100.0));
        }

        private ValidationResult RunCommand(Func<ValidationResult> command)
        {
            try
            {
                ValidationResult result = command();
                if (result == null)
                {
                    LastErrorCode = "command-failed";
                    return ValidationResult.Fail(LastErrorCode);
                }
                LastErrorCode = result.Success ? null : result.ErrorCode;
                return result;
            }
            catch (Exception)
            {
                LastErrorCode = "command-failed";
                return ValidationResult.Fail(LastErrorCode);
            }
        }

        private ValidationResult MutationDisabled()
        {
            LastErrorCode = "mutations-disabled";
            return ValidationResult.Fail(LastErrorCode);
        }

        private Projection Project(
            DepotLinkSnapshot source,
            double elapsedUt,
            IReadOnlyDictionary<string, List<MarketInterestEntry>> market)
        {
            var terminalGroups = new Dictionary<string, List<TerminalRow>>(StringComparer.Ordinal);
            var allTerminals = new List<TerminalRow>();
            for (int i = 0; i < source.Terminals.Count; i++)
            {
                TerminalSnapshot sourceTerminal = source.Terminals[i];
                Dictionary<string, int> frozenOrder;
                resourceOrder.TryGetValue(sourceTerminal.Handle, out frozenOrder);
                TerminalRow terminal = new TerminalRow(
                    sourceTerminal,
                    resolver,
                    elapsedUt,
                    source.RuntimeStatus,
                    source.UniversalTime,
                    NetRatesFor(sourceTerminal.Handle),
                    MarketInterestFor(sourceTerminal, market),
                    frozenOrder);
                if (frozenOrder == null)
                {
                    frozenOrder = new Dictionary<string, int>(StringComparer.Ordinal);
                    resourceOrder[sourceTerminal.Handle] = frozenOrder;
                }
                for (int resourceIndex = 0; resourceIndex < terminal.Resources.Count; resourceIndex++)
                    if (!frozenOrder.ContainsKey(terminal.Resources[resourceIndex].ResourceName))
                        frozenOrder.Add(terminal.Resources[resourceIndex].ResourceName, frozenOrder.Count);
                allTerminals.Add(terminal);
                List<TerminalRow> group;
                if (!terminalGroups.TryGetValue(terminal.BodyName, out group))
                {
                    group = new List<TerminalRow>();
                    terminalGroups.Add(terminal.BodyName, group);
                }
                group.Add(terminal);
            }

            var soiNames = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < source.Sois.Count; i++)
                if (terminalGroups.ContainsKey(source.Sois[i].BodyName)) soiNames.Add(source.Sois[i].BodyName);
            foreach (string bodyName in terminalGroups.Keys) soiNames.Add(bodyName);

            var sois = new List<SoiRow>();
            foreach (string bodyName in soiNames)
            {
                List<TerminalRow> group = terminalGroups[bodyName];
                group.Sort((left, right) => string.Compare(left.VesselName, right.VesselName, StringComparison.CurrentCulture));
                sois.Add(new SoiRow(bodyName, resolver.BodyName(bodyName), group.AsReadOnly()));
            }
            sois.Sort((left, right) => string.Compare(left.DisplayName, right.DisplayName, StringComparison.CurrentCulture));

            if (!initialized)
                for (int i = 0; i < sois.Count; i++) expandedSois.Add(sois[i].BodyName);
            return new Projection(sois.AsReadOnly(), allTerminals.AsReadOnly());
        }

        private void UpdateBalanceSamples(DepotLinkSnapshot source, double? realtimeSeconds)
        {
            double sampleTime = realtimeSeconds.HasValue && IsFiniteNonNegative(realtimeSeconds.Value)
                ? realtimeSeconds.Value
                : source.UniversalTime;
            var liveHandles = new HashSet<TerminalHandle>();
            for (int terminalIndex = 0; terminalIndex < source.Terminals.Count; terminalIndex++)
            {
                TerminalSnapshot terminal = source.Terminals[terminalIndex];
                liveHandles.Add(terminal.Handle);
                Dictionary<string, BalanceSample> resources;
                if (!balanceSamples.TryGetValue(terminal.Handle, out resources))
                {
                    resources = new Dictionary<string, BalanceSample>(StringComparer.Ordinal);
                    balanceSamples.Add(terminal.Handle, resources);
                }

                var liveResources = new HashSet<string>(StringComparer.Ordinal);
                for (int resourceIndex = 0; resourceIndex < terminal.Resources.Count; resourceIndex++)
                {
                    TerminalResourceSnapshot resource = terminal.Resources[resourceIndex];
                    liveResources.Add(resource.ResourceName);
                    BalanceSample sample;
                    if (!resources.TryGetValue(resource.ResourceName, out sample))
                    {
                        resources.Add(resource.ResourceName, new BalanceSample(
                            resource.AccessibleAmount,
                            source.UniversalTime,
                            sampleTime));
                        continue;
                    }

                    if (sampleTime - sample.SampleTime < BalanceSampleIntervalSeconds) continue;
                    double elapsedUt = source.UniversalTime - sample.UniversalTime;
                    if (elapsedUt > 0.0 && IsFiniteNonNegative(resource.DensityTonsPerUnit))
                    {
                        double unitsPerSecond = (resource.AccessibleAmount - sample.Amount) / elapsedUt;
                        double tonsPerDay = unitsPerSecond * resource.DensityTonsPerUnit * 21600.0;
                        sample.PublishedTonsPerDay = IsFinite(tonsPerDay) && Math.Abs(tonsPerDay) >= 1e-6
                            ? (double?)tonsPerDay
                            : null;
                    }
                    else sample.PublishedTonsPerDay = null;
                    sample.Amount = resource.AccessibleAmount;
                    sample.UniversalTime = source.UniversalTime;
                    sample.SampleTime = sampleTime;
                }

                foreach (string name in new List<string>(resources.Keys))
                    if (!liveResources.Contains(name)) resources.Remove(name);
            }

            foreach (TerminalHandle handle in new List<TerminalHandle>(balanceSamples.Keys))
                if (!liveHandles.Contains(handle)) balanceSamples.Remove(handle);
        }

        private IReadOnlyDictionary<string, double?> NetRatesFor(TerminalHandle handle)
        {
            Dictionary<string, BalanceSample> samples;
            if (!balanceSamples.TryGetValue(handle, out samples)) return null;
            var result = new Dictionary<string, double?>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, BalanceSample> item in samples)
                result[item.Key] = item.Value.PublishedTonsPerDay;
            return result;
        }

        private Dictionary<string, List<MarketInterestEntry>> BuildMarketInterest(DepotLinkSnapshot source)
        {
            var result = new Dictionary<string, List<MarketInterestEntry>>(StringComparer.Ordinal);
            var exchangeResolver = resolver as IExchangeStatePresentationResolver;
            for (int terminalIndex = 0; terminalIndex < source.Terminals.Count; terminalIndex++)
            {
                TerminalSnapshot terminal = source.Terminals[terminalIndex];
                for (int resourceIndex = 0; resourceIndex < terminal.Resources.Count; resourceIndex++)
                {
                    TerminalResourceSnapshot resource = terminal.Resources[resourceIndex];
                    if (!resource.Role.HasValue || !resource.Eligible) continue;
                    if (!IsPendingMarketState(resource.ExchangeStateCode)) continue;
                    double outstanding = resource.Role == ResourceRole.Export
                        ? resource.OfferedUnits
                        : resource.RequestedUnits;
                    if (outstanding <= MarketInterestEpsilon || !IsFinite(outstanding)) continue;
                    string key = MarketKey(terminal.BodyName, resource.ResourceName);
                    List<MarketInterestEntry> entries;
                    if (!result.TryGetValue(key, out entries))
                    {
                        entries = new List<MarketInterestEntry>();
                        result.Add(key, entries);
                    }
                    string stateCode = IsSpecificWaitState(resource.ExchangeStateCode)
                        ? resource.ExchangeStateCode
                        : resource.Role == ResourceRole.Export ? "offering" : "requesting";
                    string stateText = exchangeResolver == null ? stateCode : exchangeResolver.ExchangeState(stateCode);
                    entries.Add(new MarketInterestEntry(
                        terminal.Handle,
                        terminal.VesselName,
                        resource.Role.Value,
                        stateText));
                }
            }
            return result;
        }

        private static IReadOnlyDictionary<string, string> MarketInterestFor(
            TerminalSnapshot terminal,
            IReadOnlyDictionary<string, List<MarketInterestEntry>> market)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int resourceIndex = 0; resourceIndex < terminal.Resources.Count; resourceIndex++)
            {
                TerminalResourceSnapshot resource = terminal.Resources[resourceIndex];
                List<MarketInterestEntry> entries;
                if (!market.TryGetValue(MarketKey(terminal.BodyName, resource.ResourceName), out entries)) continue;
                var lines = new List<string>();
                for (int entryIndex = 0; entryIndex < entries.Count; entryIndex++)
                {
                    MarketInterestEntry entry = entries[entryIndex];
                    if (entry.Handle.Equals(terminal.Handle)) continue;
                    if (resource.Role.HasValue && entry.Role == resource.Role.Value) continue;
                    lines.Add(entry.VesselName + ": " + entry.StateText);
                }
                if (lines.Count > 0) result[resource.ResourceName] = string.Join("\n", lines.ToArray());
            }
            return result;
        }

        private static string MarketKey(string bodyName, string resourceName)
        {
            return (bodyName ?? string.Empty) + "\0" + (resourceName ?? string.Empty);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool IsSpecificWaitState(string code)
        {
            return string.Equals(code, "insufficient-electric-charge", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "checkpoint-capture-failed", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "exporter-resource-removal-failed", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "exporter-electric-charge-removal-failed", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "importer-resource-addition-failed", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "importer-electric-charge-removal-failed", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPendingMarketState(string code)
        {
            return string.Equals(code, "unfulfilled-offer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "unfulfilled-request", StringComparison.OrdinalIgnoreCase)
                || IsSpecificWaitState(code);
        }

        private static bool IsFiniteNonNegative(double value)
        {
            return IsFinite(value) && value >= 0.0;
        }

        private void ApplySelectionAfterRefresh(IReadOnlyList<TerminalRow> terminals)
        {
            if (!SelectedTerminal.HasValue)
            {
                SelectedTerminalRows = EmptyTerminals;
                return;
            }
            TerminalRow selected = null;
            for (int i = 0; i < terminals.Count; i++)
                if (terminals[i].Handle.Equals(SelectedTerminal.Value)) { selected = terminals[i]; break; }
            if (selected == null)
            {
                NavigateGlobal();
                return;
            }
            SelectedTerminalRows = new List<TerminalRow> { selected }.AsReadOnly();
            if (SelectedResourceName != null && FindResource(selected, SelectedResourceName) == null)
                SelectedResourceName = null;
            if (Page == ManagementPage.ResourceSettings && SelectedResource == null) Page = ManagementPage.Terminal;
        }

        private TerminalRow FindTerminal(TerminalHandle terminal)
        {
            for (int soiIndex = 0; soiIndex < Sois.Count; soiIndex++)
                for (int terminalIndex = 0; terminalIndex < Sois[soiIndex].Terminals.Count; terminalIndex++)
                    if (Sois[soiIndex].Terminals[terminalIndex].Handle.Equals(terminal)) return Sois[soiIndex].Terminals[terminalIndex];
            return null;
        }

        private ResourceRow FindResource(TerminalHandle terminal, string resourceName)
        {
            TerminalRow row = FindTerminal(terminal);
            return FindResource(row, resourceName);
        }

        private static ResourceRow FindResource(TerminalRow terminal, string resourceName)
        {
            if (terminal == null || resourceName == null) return null;
            for (int i = 0; i < terminal.Resources.Count; i++)
                if (string.Equals(terminal.Resources[i].ResourceName, resourceName, StringComparison.Ordinal)) return terminal.Resources[i];
            return null;
        }

        private SoiRow FindSoi(string bodyName)
        {
            if (bodyName == null) return null;
            for (int i = 0; i < Sois.Count; i++)
                if (string.Equals(Sois[i].BodyName, bodyName, StringComparison.Ordinal)) return Sois[i];
            return null;
        }

        private sealed class Projection
        {
            internal Projection(IReadOnlyList<SoiRow> sois, IReadOnlyList<TerminalRow> allTerminals)
            {
                Sois = sois;
                AllTerminals = allTerminals;
            }

            internal IReadOnlyList<SoiRow> Sois { get; }
            internal IReadOnlyList<TerminalRow> AllTerminals { get; }
        }

        private sealed class BalanceSample
        {
            internal BalanceSample(double amount, double universalTime, double sampleTime)
            {
                Amount = amount;
                UniversalTime = universalTime;
                SampleTime = sampleTime;
            }

            internal double Amount { get; set; }
            internal double UniversalTime { get; set; }
            internal double SampleTime { get; set; }
            internal double? PublishedTonsPerDay { get; set; }
        }

        private sealed class MarketInterestEntry
        {
            internal MarketInterestEntry(
                TerminalHandle handle,
                string vesselName,
                ResourceRole role,
                string stateText)
            {
                Handle = handle;
                VesselName = vesselName;
                Role = role;
                StateText = stateText;
            }

            internal TerminalHandle Handle { get; }
            internal string VesselName { get; }
            internal ResourceRole Role { get; }
            internal string StateText { get; }
        }
    }
}
