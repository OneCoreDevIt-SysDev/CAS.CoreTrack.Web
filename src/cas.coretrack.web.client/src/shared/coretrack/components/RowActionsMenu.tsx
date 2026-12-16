import { useRef, useState, type ComponentType } from "react";
import { IconDots } from "@tabler/icons-react";
import { toast } from "sonner";
import { ConfirmDialog } from "@shared/components/common/ConfirmDialog";
import { Button } from "@shared/components/ui/button";
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuLabel,
  DropdownMenuSeparator, DropdownMenuTrigger,
} from "@shared/components/ui/dropdown-menu";
import { usePermission } from "@shared/hooks/usePermission";
import { useIsReadOnlyView } from "@shared/coretrack/lib/readOnlyView";
import {
  confirmWording, groupRowActions, type ConfirmWording, type RowActionRule,
} from "@shared/coretrack/lib/rowActions";

/** Confirm dialog wording; see `confirmWording` for the defaults. */
export type RowActionConfirm = ConfirmWording;

export interface RowAction extends RowActionRule {
  id: string;
  label: string;
  icon?: ComponentType<{ className?: string }>;
  /** Server permission string; the action is left out when the user lacks it. */
  permission?: string;
  /**
   * Runs the action. Counts as a write (hidden while read-only) unless `readonly: true`.
   * For a confirmed action the dialog stays open (buttons disabled) until the returned
   * promise settles, then closes. Show your own success/error toasts; a rejection that
   * escapes is caught here and its message toasted, so nothing goes unhandled.
   */
  onSelect: () => void | Promise<unknown>;
  /** Ask first. Destructive actions always ask (BR-SIG-004); this only changes the wording. */
  confirm?: RowActionConfirm;
  /**
   * `onSelect` opens the action's own dialog, and that dialog is the confirmation (e.g. a required-reason dialog such
   * as Remove from Tracker or Cancel EVR), so the menu's "Are you sure?" is skipped rather than asked twice. Only for
   * a dialog that itself asks before anything changes (BR-SIG-004 still holds).
   */
  opensDialog?: boolean;
}

export interface RowActionsMenuProps {
  /** Menu header and accessible name, e.g. "Record #31". */
  label: string;
  actions: readonly RowAction[];
  /** The row's status, e.g. "Pending" | "Completed". */
  status?: string | null;
  /**
   * Force read-only. Previews and HR view-only (every effective type HR_PERSONNEL) are read-only
   * automatically (useIsReadOnlyView); this can only add read-only, never remove it.
   */
  readOnly?: boolean;
}

const FALLBACK_ERROR = "Something went wrong. Please try again.";

function toastFailure(error: unknown) {
  toast.error(error instanceof Error && error.message ? error.message : FALLBACK_ERROR);
}

/**
 * The one ⋯ button in a table's first, untitled column. Shows only the actions that
 * apply to the row (status, flags, permission, read-only), destructive ones last after
 * a divider in red, and runs every destructive action through ConfirmDialog.
 * Renders nothing when no action applies.
 */
export function RowActionsMenu({ label, actions, status, readOnly = false }: RowActionsMenuProps) {
  const { has } = usePermission();
  const readOnlyView = useIsReadOnlyView();
  // The target outlives `open` so the dialog keeps its wording while it animates closed.
  const [confirming, setConfirming] = useState<RowAction | null>(null);
  const [open, setOpen] = useState(false);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const [pending, setPending] = useState(false);

  const gated = actions.map((action) =>
    action.permission && !has(action.permission) ? { ...action, when: false } : action,
  );
  const { main, destructive } = groupRowActions(gated, { status, readOnly: readOnly || readOnlyView });

  if (main.length === 0 && destructive.length === 0 && !open) return null;

  function choose(action: RowAction) {
    if ((action.destructive || action.confirm) && !action.opensDialog) {
      setConfirming(action);
      setOpen(true);
      return;
    }
    try {
      void Promise.resolve(action.onSelect()).catch(toastFailure);
    } catch (error) {
      toastFailure(error);
    }
  }

  async function runConfirmed() {
    if (!confirming) return;
    setPending(true);
    try {
      await confirming.onSelect();
    } catch (error) {
      toastFailure(error);
    } finally {
      setPending(false);
      setOpen(false);
    }
  }

  const renderItem = (action: RowAction) => {
    const Icon = action.icon;
    return (
      <DropdownMenuItem
        key={action.id}
        variant={action.destructive ? "destructive" : "default"}
        onSelect={() => choose(action)}
      >
        {Icon ? <Icon aria-hidden /> : null}
        {action.label}
      </DropdownMenuItem>
    );
  };

  const wording = confirming ? confirmWording(confirming, label) : null;

  return (
    <>
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <Button ref={triggerRef} variant="ghost" size="icon-sm" aria-label={`Actions for ${label}`}>
            <IconDots aria-hidden />
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent align="start" className="w-auto min-w-52">
          <DropdownMenuLabel>{label}</DropdownMenuLabel>
          <DropdownMenuSeparator />
          {main.map(renderItem)}
          {main.length > 0 && destructive.length > 0 ? <DropdownMenuSeparator /> : null}
          {destructive.map(renderItem)}
        </DropdownMenuContent>
      </DropdownMenu>

      <ConfirmDialog
        open={open}
        title={wording?.title ?? "Are you sure?"}
        description={wording?.description ?? ""}
        confirmLabel={wording?.confirmLabel}
        isPending={pending}
        onConfirm={() => void runConfirmed()}
        onCancel={() => !pending && setOpen(false)}
        onCloseAutoFocus={(event) => {
          // Back to the ⋯ button. After a delete the row and its button are gone: focus stays put.
          event.preventDefault();
          if (triggerRef.current?.isConnected) triggerRef.current.focus();
        }}
      />
    </>
  );
}
