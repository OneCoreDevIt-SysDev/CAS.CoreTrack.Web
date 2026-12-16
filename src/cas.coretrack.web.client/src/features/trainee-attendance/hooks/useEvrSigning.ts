import { useState } from "react";
import { useForm } from "react-hook-form";
import { yupResolver } from "@hookform/resolvers/yup";
import { toast } from "sonner";
import { ApiError } from "@shared/api/httpClient";
import { applyServerErrors } from "@shared/lib/applyServerErrors";
import { apiErrorMessage } from "@shared/coretrack/lib/recordErrors";
import { useInvalidateEvr, useSignEvr } from "@features/trainee-attendance/queries";
import { signExplanationSchema, type SignExplanationValues } from "@features/trainee-attendance/schema";
import type { EvrSignPageDto } from "@features/trainee-attendance/types";

const FIELDS = Object.keys(signExplanationSchema.fields);

/** A 400 about the signature image: the signature dialog keeps it open and shows the message. */
const isSignatureError = (error: unknown) =>
  error instanceof ApiError && error.status === 400 && Object.keys(error.errors ?? {}).some((key) => key.toLowerCase() === "signature");

/**
 * The sign page's action (old EmployeeEvrAcknowledgement.jsx `sign`): the head signs (POST sign-head), or the trainee
 * acknowledges with an optional explanation (POST sign-trainee). The explanation is checked before the signature dialog
 * opens. On a signature 400 the dialog stays open; an explanation 400 lands on its field; a 403 / 404 / 409 (another
 * tab signed first, the request was voided, the EVR moved) shows the server's text and the page reloads its state.
 */
export function useEvrSigning(page: EvrSignPageDto) {
  const isTrainee = page.myRole === "Trainee";
  const form = useForm<SignExplanationValues>({ resolver: yupResolver(signExplanationSchema), defaultValues: { explanation: "" } });
  const [dialogOpen, setDialogOpen] = useState(false);
  const sign = useSignEvr();
  const invalidate = useInvalidateEvr();

  /** Validates the explanation, then opens the signature dialog. */
  const begin = form.handleSubmit(() => setDialogOpen(true));

  /** The signature dialog's `onSign`: resolves to close it, rejects to keep it open. */
  async function submit(signature: string) {
    const explanation = isTrainee ? form.getValues("explanation").trim() || null : null;
    try {
      const message = await sign.mutateAsync({ id: page.reportId, role: isTrainee ? "Trainee" : "Head", signature, explanation });
      toast.success(message || "Signed.");
      form.reset({ explanation: "" });
    } catch (error) {
      if (isSignatureError(error)) throw error;
      if (applyServerErrors(form, FIELDS, error)) return;
      toast.error(apiErrorMessage(error, "The EVR could not be signed. Please try again."));
      void invalidate();
    }
  }

  return { form, isTrainee, begin, submit, dialogOpen, setDialogOpen, isSigning: sign.isPending };
}

export type EvrSigning = ReturnType<typeof useEvrSigning>;
