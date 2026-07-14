using System;
using System.Collections.Generic;
using System.Globalization;
using DepotLink.Api;
using DepotLink.Domain;

namespace DepotLink.UI
{
    public interface IUiPresentationResolver
    {
        string BodyName(string bodyName);
        string ResourceName(string resourceName);
        string TerminalStatus(string statusCode);
        string ResourceStatus(string statusCode);
        string Situation(string situationCode);
        string RuntimeStatus(ResourceCacheAdapterState adapterState, string statusCode);
    }

    internal interface IExchangeStatePresentationResolver
    {
        string ExchangeState(string stateCode);
    }

    internal interface IResourceJobPresentationResolver
    {
        string ResourceJobStatus(ResourceJobState state, double? estimatedCompletionSeconds);
    }

    public sealed class RawUiPresentationResolver : IUiPresentationResolver, IResourceJobPresentationResolver
    {
        public string BodyName(string bodyName) => bodyName ?? string.Empty;
        public string ResourceName(string resourceName) => resourceName ?? string.Empty;
        public string TerminalStatus(string statusCode) => statusCode ?? string.Empty;
        public string ResourceStatus(string statusCode) => statusCode ?? string.Empty;
        public string Situation(string situationCode) => situationCode ?? string.Empty;
        public string RuntimeStatus(ResourceCacheAdapterState adapterState, string statusCode) => statusCode ?? adapterState.ToString();
        public string ResourceJobStatus(ResourceJobState state, double? estimatedCompletionSeconds)
        {
            return state == ResourceJobState.None
                ? string.Empty
                : state.ToString().ToLowerInvariant();
        }
    }

    public enum ManagementPage
    {
        Global,
        Terminal,
        ResourceSettings
    }

    public enum SituationIcon
    {
        Surface,
        Orbit
    }

    public enum ResourceJobState
    {
        None,
        Running,
        Waiting,
        Standby,
        Blocked
    }

    public sealed class ResourceRow
    {
        private const double RecentActivityWindowFloorSeconds = 1.0;
        private const double RecentActivityIntervalMultiplier = 2.0;

        internal ResourceRow(TerminalResourceSnapshot snapshot, IUiPresentationResolver resolver)
            : this(snapshot, resolver, 0.0, false, false, null, 0.0, null, null)
        {
        }

        internal ResourceRow(
            TerminalResourceSnapshot snapshot,
            IUiPresentationResolver resolver,
            double elapsedUt,
            bool terminalBlocked,
            bool runtimeBlocked,
            TerminalActivitySnapshot activity,
            double snapshotUniversalTime,
            double? netRateTonsPerDay,
            string marketInterestTooltip)
        {
            ResourceName = snapshot.ResourceName;
            DisplayName = resolver.ResourceName(snapshot.ResourceName);
            AccessibleAmount = snapshot.AccessibleAmount;
            AccessibleCapacity = snapshot.AccessibleCapacity;
            TotalAmount = snapshot.TotalAmount;
            TotalCapacity = snapshot.TotalCapacity;
            Eligible = snapshot.Eligible;
            StatusCode = snapshot.StatusCode;
            StatusText = resolver.ResourceStatus(snapshot.StatusCode);
            Role = snapshot.Role;
            TargetPercent = snapshot.TargetPercent;
            MarginPercent = snapshot.MarginPercent;
            OfferedUnits = snapshot.OfferedUnits;
            RequestedUnits = snapshot.RequestedUnits;
            MatchedUnits = snapshot.MatchedUnits;
            ExchangeStateCode = snapshot.ExchangeStateCode;
            var exchangeResolver = resolver as IExchangeStatePresentationResolver;
            ExchangeStateText = exchangeResolver == null ? snapshot.ExchangeStateCode : exchangeResolver.ExchangeState(snapshot.ExchangeStateCode);

            double observedTransferRate = CurrentTransferRateUnitsPerSecond(snapshot, activity, snapshotUniversalTime, elapsedUt);
            JobState = ClassifyJobState(snapshot, terminalBlocked || runtimeBlocked, observedTransferRate);
            EstimatedCompletionSeconds = EstimateCompletionSeconds(snapshot, observedTransferRate, JobState);
            var jobResolver = resolver as IResourceJobPresentationResolver;
            JobStatusText = jobResolver == null
                ? (JobState == ResourceJobState.None
                    ? string.Empty
                    : JobState.ToString().ToLowerInvariant())
                : jobResolver.ResourceJobStatus(JobState, null);
            EtaText = EstimatedCompletionSeconds.HasValue
                ? FormatDuration(EstimatedCompletionSeconds.Value)
                : string.Empty;
            NetRateTonsPerDay = netRateTonsPerDay;
            MarketInterestTooltip = marketInterestTooltip ?? string.Empty;
        }

        public string ResourceName { get; }
        public string DisplayName { get; }
        public double AccessibleAmount { get; }
        public double AccessibleCapacity { get; }
        public double TotalAmount { get; }
        public double TotalCapacity { get; }
        public bool Eligible { get; }
        public string StatusCode { get; }
        public string StatusText { get; }
        public ResourceRole? Role { get; }
        public double? TargetPercent { get; }
        public double? MarginPercent { get; }
        public double OfferedUnits { get; }
        public double RequestedUnits { get; }
        public double MatchedUnits { get; }
        public string ExchangeStateCode { get; }
        public string ExchangeStateText { get; }
        public ResourceJobState JobState { get; }
        public double? EstimatedCompletionSeconds { get; }
        public string JobStatusText { get; }
        public string EtaText { get; }
        public double? NetRateTonsPerDay { get; }
        public string MarketInterestTooltip { get; }

        public bool HasRole => Role.HasValue;
        public bool IsActionable => Eligible
            && !string.Equals(ExchangeStateCode, "ineligible-resource", StringComparison.OrdinalIgnoreCase);
        public bool IsWarning => string.Equals(ExchangeStateCode, "blocked", StringComparison.OrdinalIgnoreCase)
            || string.Equals(ExchangeStateCode, "ineligible-resource", StringComparison.OrdinalIgnoreCase);
        public bool IsFulfilled => string.Equals(ExchangeStateCode, "fulfilled", StringComparison.OrdinalIgnoreCase);
        public bool IsOffering => Role == ResourceRole.Export;
        public bool IsRequesting => Role == ResourceRole.Import;
        public bool HasMarketInterest => !string.IsNullOrEmpty(MarketInterestTooltip);
        public bool IsElectricChargeLimited => string.Equals(
            ExchangeStateCode, "insufficient-electric-charge", StringComparison.OrdinalIgnoreCase);
        public bool IsActiveExchange => JobState == ResourceJobState.Running;
        public string JobSummaryText => string.IsNullOrEmpty(EtaText) ? JobStatusText : JobStatusText + " " + EtaText;

        public static string FormatDuration(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0.0) return string.Empty;
            const long secondsPerMinute = 60L;
            const long secondsPerHour = 60L * secondsPerMinute;
            const long secondsPerKerbinDay = 6L * secondsPerHour;
            const long maximumDays = 999L;
            if (seconds >= maximumDays * secondsPerKerbinDay) return "T-999d+";

            long totalSeconds = Math.Max(1L, (long)Math.Round(seconds, MidpointRounding.AwayFromZero));
            if (totalSeconds < secondsPerMinute)
                return "T-" + totalSeconds.ToString(CultureInfo.InvariantCulture) + "s";

            long totalMinutes = totalSeconds / secondsPerMinute;
            long remainderSeconds = totalSeconds % secondsPerMinute;
            if (totalSeconds < secondsPerHour)
            {
                string value = "T-" + totalMinutes.ToString(CultureInfo.InvariantCulture) + "m";
                return remainderSeconds == 0L
                    ? value
                    : value + remainderSeconds.ToString("00", CultureInfo.InvariantCulture) + "s";
            }

            long totalHours = totalSeconds / secondsPerHour;
            long minutes = totalMinutes % 60L;
            if (totalSeconds < secondsPerKerbinDay)
            {
                string value = "T-" + totalHours.ToString(CultureInfo.InvariantCulture) + "h";
                return minutes == 0L
                    ? value
                    : value + minutes.ToString("00", CultureInfo.InvariantCulture) + "m";
            }

            long days = totalSeconds / secondsPerKerbinDay;
            long hours = totalHours % 6L;
            string dayValue = "T-" + days.ToString(CultureInfo.InvariantCulture) + "d";
            return hours == 0L
                ? dayValue
                : dayValue + hours.ToString(CultureInfo.InvariantCulture) + "h";
        }

        public int AccessiblePercent => AccessibleCapacity <= 0.0
            ? 0
            : (int)Math.Round(Math.Max(0.0, Math.Min(100.0, AccessibleAmount / AccessibleCapacity * 100.0)), MidpointRounding.AwayFromZero);

        public string TooltipText
        {
            get
            {
                string stateText = JobState == ResourceJobState.Running
                    ? JobSummaryText
                    : ExchangeStateText;
                return DisplayName + "\n"
                    + AccessibleAmount.ToString("N3", CultureInfo.InvariantCulture) + " / "
                    + AccessibleCapacity.ToString("N3", CultureInfo.InvariantCulture) + "\n"
                    + stateText;
            }
        }

        private static ResourceJobState ClassifyJobState(
            TerminalResourceSnapshot snapshot,
            bool presentationBlocked,
            double observedTransferRate)
        {
            if (!snapshot.Role.HasValue) return ResourceJobState.None;
            if (presentationBlocked || string.Equals(snapshot.ExchangeStateCode, "blocked", StringComparison.OrdinalIgnoreCase))
                return ResourceJobState.Blocked;
            if (string.Equals(snapshot.ExchangeStateCode, "fulfilled", StringComparison.OrdinalIgnoreCase))
                return ResourceJobState.Standby;

            double gap = snapshot.Role.Value == ResourceRole.Export ? snapshot.OfferedUnits : snapshot.RequestedUnits;
            if (!IsFinitePositive(gap)) return ResourceJobState.Standby;
            return IsFinitePositive(observedTransferRate) || IsFinitePositive(snapshot.MatchedUnits)
                ? ResourceJobState.Running
                : ResourceJobState.Waiting;
        }

        private static double? EstimateCompletionSeconds(
            TerminalResourceSnapshot snapshot,
            double observedTransferRate,
            ResourceJobState state)
        {
            if (state != ResourceJobState.Running || !snapshot.Role.HasValue)
                return null;

            double gap = snapshot.Role.Value == ResourceRole.Export ? snapshot.OfferedUnits : snapshot.RequestedUnits;
            if (double.IsNaN(gap) || double.IsInfinity(gap) || gap <= 0.0)
                return null;
            if (!IsFinitePositive(observedTransferRate))
                return null;
            double seconds = gap / observedTransferRate;
            return double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0.0 ? (double?)null : seconds;
        }

        private static double CurrentTransferRateUnitsPerSecond(
            TerminalResourceSnapshot snapshot,
            TerminalActivitySnapshot activity,
            double snapshotUniversalTime,
            double fallbackElapsedUt)
        {
            if (activity != null
                && IsFinitePositive(activity.ElapsedUniversalTime)
                && IsRecentActivity(activity, snapshotUniversalTime, fallbackElapsedUt))
            {
                for (int i = 0; i < activity.Resources.Count; i++)
                {
                    ResourceActivitySnapshot resource = activity.Resources[i];
                    if (!string.Equals(resource.ResourceName, snapshot.ResourceName, StringComparison.Ordinal)) continue;
                    double units = snapshot.Role == ResourceRole.Export
                        ? resource.ExportedUnits
                        : resource.ImportedUnits;
                    if (IsFinitePositive(units)) return units / activity.ElapsedUniversalTime;
                    break;
                }
            }

            return IsFinitePositive(snapshot.MatchedUnits) && IsFinitePositive(fallbackElapsedUt)
                ? snapshot.MatchedUnits / fallbackElapsedUt
                : 0.0;
        }

        private static bool IsRecentActivity(
            TerminalActivitySnapshot activity,
            double snapshotUniversalTime,
            double fallbackElapsedUt)
        {
            if (activity == null || !IsFiniteNonNegative(snapshotUniversalTime)
                || !IsFiniteNonNegative(activity.UniversalTime)) return false;
            double age = snapshotUniversalTime - activity.UniversalTime;
            if (double.IsNaN(age) || double.IsInfinity(age) || age < -1e-6) return false;

            double observedInterval = IsFinitePositive(activity.ElapsedUniversalTime)
                ? activity.ElapsedUniversalTime
                : 0.0;
            double currentInterval = IsFinitePositive(fallbackElapsedUt) ? fallbackElapsedUt : 0.0;
            double adaptiveWindow = RecentActivityIntervalMultiplier * Math.Max(observedInterval, currentInterval);
            if (double.IsNaN(adaptiveWindow) || double.IsInfinity(adaptiveWindow)) adaptiveWindow = RecentActivityWindowFloorSeconds;
            double window = Math.Max(RecentActivityWindowFloorSeconds, adaptiveWindow);
            return age <= window + 1e-6;
        }

        private static bool IsFiniteNonNegative(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0.0;
        }

        private static bool IsFinitePositive(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) && value > 0.0;
        }
    }

    public sealed class TerminalRow
    {
        internal TerminalRow(TerminalSnapshot snapshot, IUiPresentationResolver resolver)
            : this(snapshot, resolver, 0.0, null, 0.0, null, null, null)
        {
        }

        internal TerminalRow(
            TerminalSnapshot snapshot,
            IUiPresentationResolver resolver,
            double elapsedUt,
            RuntimeStatusSnapshot runtimeStatus,
            double snapshotUniversalTime,
            IReadOnlyDictionary<string, double?> netRates,
            IReadOnlyDictionary<string, string> marketInterestTooltips,
            IReadOnlyDictionary<string, int> frozenResourceOrder)
        {
            Handle = snapshot.Handle;
            BodyName = snapshot.BodyName;
            BodyDisplayName = resolver.BodyName(snapshot.BodyName);
            VesselName = snapshot.VesselName;
            AutomationEnabled = snapshot.AutomationEnabled;
            StatusCode = snapshot.StatusCode;
            StatusText = resolver.TerminalStatus(snapshot.StatusCode);
            ThroughputTonsPerDay = snapshot.ThroughputTonsPerDay;
            Location = snapshot.Location;
            SituationCode = snapshot.SituationCode;
            SituationText = resolver.Situation(snapshot.SituationCode);
            SituationIcon = snapshot.Location == TerminalLocationKind.Orbit ? UI.SituationIcon.Orbit : UI.SituationIcon.Surface;

            bool terminalBlocked = IsTerminalEligibilityBlocked(snapshot.StatusCode);
            bool runtimeBlocked = IsRuntimeBlocked(runtimeStatus);
            var resourceRows = new List<ResourceRow>();
            for (int i = 0; i < snapshot.Resources.Count; i++)
            {
                TerminalResourceSnapshot resource = snapshot.Resources[i];
                if (!resource.Eligible
                    || string.Equals(resource.ExchangeStateCode, "ineligible-resource", StringComparison.OrdinalIgnoreCase)) continue;
                double? netRate = null;
                if (netRates != null) netRates.TryGetValue(resource.ResourceName, out netRate);
                string interestTooltip = null;
                if (marketInterestTooltips != null) marketInterestTooltips.TryGetValue(resource.ResourceName, out interestTooltip);
                resourceRows.Add(new ResourceRow(resource, resolver, elapsedUt, terminalBlocked, runtimeBlocked,
                    snapshot.LastActivity, snapshotUniversalTime, netRate, interestTooltip));
            }
            resourceRows.Sort((left, right) => CompareResources(left, right, frozenResourceOrder));
            Resources = resourceRows.AsReadOnly();

            HasExport = false;
            HasImport = false;
            ExportJobState = ResourceJobState.None;
            ImportJobState = ResourceJobState.None;
            HasWarning = IsTerminalWarning(snapshot.StatusCode);
            var states = new List<string>();
            var exportStates = new List<string>();
            var importStates = new List<string>();
            var warningStates = new List<string>();
            var electricChargeStates = new List<string>();
            for (int i = 0; i < resourceRows.Count; i++)
            {
                ResourceRow resource = resourceRows[i];
                if (resource.Role == ResourceRole.Export)
                {
                    HasExport = true;
                    ExportJobState = AggregateJobState(ExportJobState, resource.JobState);
                }
                if (resource.Role == ResourceRole.Import)
                {
                    HasImport = true;
                    ImportJobState = AggregateJobState(ImportJobState, resource.JobState);
                }
                HasWarning |= resource.IsWarning;
                if (resource.IsWarning || resource.IsOffering || resource.IsRequesting || resource.IsFulfilled)
                    states.Add(resource.DisplayName + ": " + (resource.HasRole ? resource.JobSummaryText : resource.ExchangeStateText));
                if (resource.Role == ResourceRole.Export) exportStates.Add(resource.DisplayName + ": " + resource.JobSummaryText);
                if (resource.Role == ResourceRole.Import) importStates.Add(resource.DisplayName + ": " + resource.JobSummaryText);
                if (resource.IsWarning) warningStates.Add(resource.DisplayName + ": " + resource.ExchangeStateText);
                if (resource.IsElectricChargeLimited)
                    electricChargeStates.Add(resource.DisplayName + ": " + resource.ExchangeStateText);
            }
            AggregateTooltip = states.Count == 0 ? StatusText : string.Join("\n", states.ToArray());
            ExportTooltip = string.Join("\n", exportStates.ToArray());
            ImportTooltip = string.Join("\n", importStates.ToArray());
            WarningTooltip = warningStates.Count == 0 ? StatusText : string.Join("\n", warningStates.ToArray());
            HasElectricChargeShortage = electricChargeStates.Count > 0;
            ElectricChargeTooltip = string.Join("\n", electricChargeStates.ToArray());
        }

        public TerminalHandle Handle { get; }
        public string BodyName { get; }
        public string BodyDisplayName { get; }
        public string VesselName { get; }
        public bool AutomationEnabled { get; }
        public string StatusCode { get; }
        public string StatusText { get; }
        public double ThroughputTonsPerDay { get; }
        public TerminalLocationKind Location { get; }
        public string SituationCode { get; }
        public string SituationText { get; }
        public SituationIcon SituationIcon { get; }
        public IReadOnlyList<ResourceRow> Resources { get; }
        public bool HasExport { get; }
        public bool HasImport { get; }
        public ResourceJobState ExportJobState { get; }
        public ResourceJobState ImportJobState { get; }
        public bool HasWarning { get; }
        public string AggregateTooltip { get; }
        public string ExportTooltip { get; }
        public string ImportTooltip { get; }
        public string WarningTooltip { get; }
        public bool HasElectricChargeShortage { get; }
        public string ElectricChargeTooltip { get; }

        private static int CompareResources(
            ResourceRow left,
            ResourceRow right,
            IReadOnlyDictionary<string, int> frozenResourceOrder)
        {
            int leftIndex = 0;
            int rightIndex = 0;
            bool leftFrozen = frozenResourceOrder != null && frozenResourceOrder.TryGetValue(left.ResourceName, out leftIndex);
            bool rightFrozen = frozenResourceOrder != null && frozenResourceOrder.TryGetValue(right.ResourceName, out rightIndex);
            if (leftFrozen && rightFrozen) return leftIndex.CompareTo(rightIndex);
            if (leftFrozen) return -1;
            if (rightFrozen) return 1;

            int leftRank = left.IsActiveExchange ? 0 : left.HasMarketInterest ? 1 : 2;
            int rightRank = right.IsActiveExchange ? 0 : right.HasMarketInterest ? 1 : 2;
            int rank = leftRank.CompareTo(rightRank);
            return rank != 0
                ? rank
                : string.Compare(left.DisplayName, right.DisplayName, StringComparison.CurrentCulture);
        }

        private static bool IsTerminalWarning(string statusCode)
        {
            return !string.Equals(statusCode, "ok", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(statusCode, "active", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(statusCode, "transferring", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(statusCode, "eligible", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsTerminalEligibilityBlocked(string statusCode)
        {
            return !string.Equals(statusCode, "ok", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(statusCode, "active", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(statusCode, "transferring", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(statusCode, "eligible", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRuntimeBlocked(RuntimeStatusSnapshot runtimeStatus)
        {
            if (runtimeStatus == null) return false;
            return !runtimeStatus.MutationsEnabled;
        }

        internal static ResourceJobState AggregateJobState(ResourceJobState current, ResourceJobState candidate)
        {
            return JobStatePriority(candidate) > JobStatePriority(current) ? candidate : current;
        }

        private static int JobStatePriority(ResourceJobState state)
        {
            switch (state)
            {
                case ResourceJobState.Blocked: return 4;
                case ResourceJobState.Waiting: return 3;
                case ResourceJobState.Running: return 2;
                case ResourceJobState.Standby: return 1;
                default: return 0;
            }
        }
    }

    public sealed class SoiRow
    {
        internal SoiRow(string bodyName, string displayName, IReadOnlyList<TerminalRow> terminals)
        {
            BodyName = bodyName;
            DisplayName = displayName;
            Terminals = terminals;
            HasExport = false;
            HasImport = false;
            HasWarning = false;
            var stateLines = new List<string>();
            var exportLines = new List<string>();
            var importLines = new List<string>();
            var warningLines = new List<string>();
            for (int i = 0; i < terminals.Count; i++)
            {
                TerminalRow terminal = terminals[i];
                HasExport |= terminal.HasExport;
                HasImport |= terminal.HasImport;
                HasWarning |= terminal.HasWarning;
                if (terminal.HasWarning) warningLines.Add(terminal.VesselName + ": " + terminal.StatusText);
                if (terminal.HasExport) exportLines.Add(terminal.VesselName + ": " + terminal.ExportTooltip);
                if (terminal.HasImport) importLines.Add(terminal.VesselName + ": " + terminal.ImportTooltip);
                for (int resourceIndex = 0; resourceIndex < terminal.Resources.Count; resourceIndex++)
                {
                    ResourceRow resource = terminal.Resources[resourceIndex];
                    if (resource.Role.HasValue) stateLines.Add(terminal.VesselName + " / " + resource.DisplayName + ": " + resource.ExchangeStateText);
                    if (resource.IsWarning) warningLines.Add(resource.DisplayName + ": " + resource.ExchangeStateText);
                }
            }
            AggregateTooltip = stateLines.Count == 0 ? string.Empty : string.Join("\n", stateLines.ToArray());
            ExportTooltip = exportLines.Count == 0 ? AggregateTooltip : string.Join("\n", exportLines.ToArray());
            ImportTooltip = importLines.Count == 0 ? AggregateTooltip : string.Join("\n", importLines.ToArray());
            WarningTooltip = warningLines.Count == 0 ? string.Empty : string.Join("\n", warningLines.ToArray());
        }

        public string BodyName { get; }
        public string DisplayName { get; }
        public IReadOnlyList<TerminalRow> Terminals { get; }
        public bool HasExport { get; }
        public bool HasImport { get; }
        public bool HasWarning { get; }
        public string AggregateTooltip { get; }
        public string ExportTooltip { get; }
        public string ImportTooltip { get; }
        public string WarningTooltip { get; }
    }
}
