import { IconPlus } from "@tabler/icons-react";
import { PageHeader } from "@shared/components/common/PageHeader";
import { Button } from "@shared/components/ui/button";
import { RuleSetDialog } from "@features/trainee-attendance/components/dialogs/RuleSetDialog";
import { RuleSettingsContent } from "@features/trainee-attendance/components/rules/RuleSettingsContent";
import { useRuleSettingsPage } from "@features/trainee-attendance/hooks/useRuleSettingsPage";

/**
 * Rule Settings (prototype §2; old RuleSettings.jsx; route `/trainee-attendance/rule-settings`): every rule set
 * version with its levels, the one in effect today marked, and New rule set version (BR-EVR-006: versions are never
 * edited). Guarded by evr.settings; the server also requires reach All for the create (403 otherwise).
 */
export default function RuleSettingsPage() {
  const page = useRuleSettingsPage();

  return (
    <div className="min-w-0 space-y-6">
      <PageHeader
        title="Rule Settings"
        description="The attendance bounds, scores and sanctions for each EVR level. A new version applies to trainees who start on or after its effective date."
        action={page.canCreate && page.versions.length > 0
          ? <Button onClick={page.openNew} className="shrink-0"><IconPlus aria-hidden />New rule set version</Button>
          : null}
      />
      <RuleSettingsContent page={page} />
      {page.creating ? <RuleSetDialog base={page.base} onClose={page.closeNew} /> : null}
    </div>
  );
}
