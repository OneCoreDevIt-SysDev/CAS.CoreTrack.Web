import { useId } from "react";
import { useFormContext, useWatch } from "react-hook-form";
import { Label } from "@shared/components/ui/label";
import { Textarea } from "@shared/components/ui/textarea";
import { cn } from "@shared/lib/cn";

interface LimitedTextAreaProps {
  name: string;
  label: string;
  /** The server's length limit; a counter shows how much is left. */
  maxLength: number;
  rows?: number;
  required?: boolean;
  hint?: string;
  disabled?: boolean;
}

/**
 * A labelled textarea for a reason or a remark, with the server's character limit counted under it and its inline
 * error. Reads the form from `FormProvider`.
 */
export function LimitedTextArea({ name, label, maxLength, rows = 3, required = true, hint, disabled = false }: LimitedTextAreaProps) {
  const id = useId();
  const { register, control, formState } = useFormContext();
  const value = useWatch({ control, name }) as string | undefined;
  const error = formState.errors[name]?.message as string | undefined;
  const used = value?.length ?? 0;

  return (
    <div className="min-w-0 space-y-1.5">
      <Label htmlFor={id}>
        {label}
        {required ? <span aria-hidden className="text-destructive">*</span> : null}
      </Label>
      <Textarea
        id={id} rows={rows} disabled={disabled} aria-required={required || undefined}
        aria-invalid={error ? true : undefined} aria-describedby={`${id}-count${error ? ` ${id}-error` : ""}`}
        {...register(name)}
      />
      <div className="flex flex-wrap items-start justify-between gap-2 text-xs text-muted-foreground">
        <span>{hint}</span>
        <span id={`${id}-count`} className={cn("tabular-nums", used > maxLength && "text-destructive")}>
          {used.toLocaleString()} / {maxLength.toLocaleString()}
        </span>
      </div>
      {error ? <p id={`${id}-error`} role="alert" className="text-sm text-destructive">{error}</p> : null}
    </div>
  );
}
