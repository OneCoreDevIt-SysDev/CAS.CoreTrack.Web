import { SignPageLoader } from "@features/trainee-attendance/components/sign/SignPageLoader";
import { SignRecord } from "@features/trainee-attendance/components/sign/SignRecord";

/**
 * The EVR sign page (route `/trainee-attendance/sign/{reportId}`, which the signing e-mails link to). It serves both
 * signers: the head named on the request is e-mailed first and signs; the trainee is e-mailed after and acknowledges,
 * with an optional explanation (BR-EVR-004). The server's `myRole`, `canSign` and `waitingMessage` decide what shows.
 * Guarded by evr.acknowledge; 404 out of reach (the not-found page), 403 for a caller who is not a signer.
 */
export default function EvrSignPage() {
  return <SignPageLoader>{(page) => <SignRecord page={page} />}</SignPageLoader>;
}
