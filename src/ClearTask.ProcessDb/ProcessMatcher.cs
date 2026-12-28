using ClearTask.Core;

namespace ClearTask.ProcessDb;

public sealed class ProcessMatcher : IProcessMatcher
{
    private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
    private readonly ISafetyPolicy policy = new SafetyPolicy();

    public MatchResult Match(IProcessDatabase database, ProcessEvidence evidence)
    {
        int build = Environment.OSVersion.Version.Build;
        var candidates = database.Find(evidence.ExecutableName)
            .Where(r => !(build < r.Match.MinWindowsBuild || build > r.Match.MaxWindowsBuild)).ToArray();
        var services = evidence.HostedServices;
        bool host = IgnoreCase.Equals(evidence.ExecutableName, "svchost.exe");
        var matched = new List<ProcessRule>();
        var reasons = new HashSet<string>();
        bool partial = false;
        bool ambiguous = false;
        bool mismatch = false;

        void Resolve(IEnumerable<ProcessRule> rules)
        {
            var accepted = new List<ProcessRule>();
            var failed = new HashSet<string>();
            foreach (var rule in rules)
            {
                var error = Validate(rule, evidence);
                if (error != null) failed.Add(error);
                else accepted.Add(rule);
            }
            if (accepted.Count == 0)
            {
                reasons.UnionWith(failed);
                mismatch |= failed.Count != 0;
                partial = true;
                return;
            }
            ambiguous |= accepted.Count > 1;
            foreach (var rule in accepted)
            {
                var match = rule.Match;
                partial |= rule.VerificationStatus != "verified" ||
                    evidence.Path == null || !match.Signature.Required ||
                    !match.Signature.AllowOfflineVerified ||
                    evidence.Signature.State != SignatureState.ValidOfflineRevocationUnchecked ||
                    match.ParentValidationMode == "required" &&
                        (evidence.Parent != ParentState.Present || evidence.ParentExecutable == null);
                if (!matched.Contains(rule)) matched.Add(rule);
            }
        }

        var generic = candidates.Where(r => r.Match.ServiceNames is not { Length: > 0 }).ToArray();

        if (host || candidates.Any(r => r.Match.ServiceNames is { Length: > 0 }))
        {
            if (services is not { Count: > 0 }) partial = true;
            else foreach (var service in services)
                Resolve(candidates.Where(r => r.Match.ServiceNames?.Contains(service, IgnoreCase) == true));
        }

        if (matched.Count == 0 && generic.Length > 0) Resolve(generic);

        var state = candidates.Length == 0 ? VerificationState.Unknown :
            mismatch ? VerificationState.Mismatch : ambiguous ? VerificationState.Ambiguous :
            partial || matched.Count == 0 ? VerificationState.Partial : VerificationState.Verified;
        var decision = policy.Evaluate(evidence.Critical, false, state,
            matched.Select(r => ((SafetyLevel?)r.Safety.Level, r.Safety.Action, r.Safety.RequiresConfirmation)),
            host || services?.Count > 1);
        var ordered = matched.OrderByDescending(r => r.Match.ServiceNames?.Length > 0)
            .ThenByDescending(r => r.Safety.Level).ToArray();
        return new(state, decision, ordered, reasons.ToArray());
    }

    private static string? Validate(ProcessRule rule, ProcessEvidence evidence)
    {
        var match = rule.Match;
        if (evidence.Signature.State is SignatureState.Invalid or SignatureState.Untrusted)
            return "signature";
        if (evidence.Path != null && !match.PathGlobs.Any(p => PathGlob.Matches(p, evidence.Path)))
            return "path";
        if (match.ParentValidationMode == "required" && evidence.Parent == ParentState.Present &&
            evidence.ParentExecutable != null &&
            match.ParentExecutables?.Contains(evidence.ParentExecutable, IgnoreCase) != true)
            return "parent";

        var sig = evidence.Signature;
        var expected = match.Signature;
        if (sig.State == SignatureState.Unknown) return null;
        if (expected.Required && sig.State != SignatureState.ValidOfflineRevocationUnchecked)
            return "signature";
        if (expected.IsMicrosoftSigned.HasValue && expected.IsMicrosoftSigned != sig.IsMicrosoftSigned)
            return "microsoft-root";
        if (rule.VerificationStatus == "draft") return null;
        if (expected.SignerCNs is { Length: > 0 } names && !names.Contains(sig.SignerCommonName, IgnoreCase))
            return "signer";
        if (expected.CertificateThumbprints is { Length: > 0 } pins &&
            !pins.Contains(sig.Thumbprint, IgnoreCase) && !pins.Contains(sig.Sha1Thumbprint, IgnoreCase))
            return "thumbprint";
        return null;
    }
}
