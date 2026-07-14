using System;
using DepotLink.Api;
using KSP.Localization;

namespace DepotLink.UI
{
    internal sealed class KspUiPresentationResolver : IUiPresentationResolver, IExchangeStatePresentationResolver,
        IResourceJobPresentationResolver
    {
        public string BodyName(string bodyName)
        {
            if (FlightGlobals.Bodies != null)
                for (int i = 0; i < FlightGlobals.Bodies.Count; i++)
                    if (string.Equals(FlightGlobals.Bodies[i].bodyName, bodyName, StringComparison.Ordinal))
                        return UiCodeMapping.BodyDisplayName(FlightGlobals.Bodies[i].bodyDisplayName);
            return bodyName ?? string.Empty;
        }

        public string ResourceName(string resourceName)
        {
            PartResourceDefinition definition = Definition(resourceName);
            return definition == null ? resourceName ?? string.Empty : Localizer.Format(definition.displayName);
        }

        public string TerminalStatus(string statusCode)
        {
            return L(UiCodeMapping.TerminalStatusTag(statusCode));
        }

        public string ResourceStatus(string statusCode)
        {
            return L(UiCodeMapping.ResourceStatusTag(statusCode));
        }

        public string Situation(string situationCode)
        {
            return L(UiCodeMapping.SituationTag(situationCode));
        }

        public string ExchangeState(string stateCode)
        {
            return L(UiCodeMapping.ExchangeStateTag(stateCode));
        }

        public string ResourceJobStatus(ResourceJobState state, double? estimatedCompletionSeconds)
        {
            string label;
            switch (state)
            {
                case ResourceJobState.Running: label = L("#LOC_DepotLink_UI_JobRunning"); break;
                case ResourceJobState.Waiting: label = L("#LOC_DepotLink_UI_JobWaiting"); break;
                case ResourceJobState.Standby: label = L("#LOC_DepotLink_UI_JobStandby"); break;
                case ResourceJobState.Blocked: label = L("#LOC_DepotLink_UI_JobBlocked"); break;
                default: return string.Empty;
            }
            return label;
        }

        public string RuntimeStatus(ResourceCacheAdapterState adapterState, string statusCode)
        {
            return L(UiCodeMapping.RuntimeStatusTag(adapterState, statusCode));
        }

        private static PartResourceDefinition Definition(string resourceName)
        {
            return PartResourceLibrary.Instance == null || string.IsNullOrEmpty(resourceName)
                ? null
                : PartResourceLibrary.Instance.GetDefinition(resourceName);
        }

        private static string L(string tag) => Localizer.Format(tag);
    }
}
