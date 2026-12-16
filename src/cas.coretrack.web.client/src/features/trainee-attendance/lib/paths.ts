import { generatePath } from "react-router-dom";
import { ROUTES } from "@app/routes/routes.config";

/** The Trainee Detail of one enrolment (ruling R21: the Level 4 alert email links to the same route). */
export const traineePath = (enrolmentId: number) =>
  generatePath(ROUTES.traineeAttendanceTrainee, { enrolmentId: String(enrolmentId) });

/** The EVR detail of one report (from Violation Reports and the Trainee Detail's Violation reports tab). */
export const reportPath = (reportId: number) =>
  generatePath(ROUTES.traineeAttendanceReport, { reportId: String(reportId) });
