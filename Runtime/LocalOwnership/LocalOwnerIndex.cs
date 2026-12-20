using UnityEngine;
namespace RiseOn.Localization.LocalOwnership {
    internal sealed class LocalOwnerIndex : ScriptableObject {
        internal const string ResourcePath = "RiseOnLocalization/LocalOwnerIndex";
        [SerializeField] internal string preparedJson;
        internal LocalOwnerBuildPlan Read() {
            var plan = JsonUtility.FromJson<LocalOwnerBuildPlan>(preparedJson);
            if (plan == null)
                throw new System.InvalidOperationException("Missing local-owner preparation.");
            plan.Validate(name => System.Type.GetType(name, false));
            return plan;
        }
    }
}