import { useState } from "react";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@shared/components/ui/tabs";
import { CertificationTab } from "@features/trainee-attendance/components/trainee/CertificationTab";
import { DayByDayTab } from "@features/trainee-attendance/components/trainee/DayByDayTab";
import { LevelEventsTab } from "@features/trainee-attendance/components/trainee/LevelEventsTab";
import { RemarksTab } from "@features/trainee-attendance/components/trainee/RemarksTab";
import { TraineeReportsTab } from "@features/trainee-attendance/components/trainee/TraineeReportsTab";
import { remarksTimeline } from "@features/trainee-attendance/lib/remarks";
import type { EvrTraineeDetailDto } from "@features/trainee-attendance/types";

type TraineeTab = "days" | "events" | "reports" | "remarks" | "certification";

interface TraineeTabsProps {
  detail: EvrTraineeDetailDto;
  canAddRemark: boolean;
  onAddRemark: () => void;
  canRaise: boolean;
  onRaise: () => void;
}

/**
 * The Trainee Detail tabs (prototype §2): Day by day, Level events, Violation reports, Remarks, Certification. On
 * narrow screens the tab bar scrolls sideways rather than wrapping.
 */
export function TraineeTabs({ detail, canAddRemark, onAddRemark, canRaise, onRaise }: TraineeTabsProps) {
  const [tab, setTab] = useState<TraineeTab>("days");
  const timeline = remarksTimeline(detail);

  return (
    <Tabs value={tab} onValueChange={(value) => setTab(value as TraineeTab)} className="min-w-0">
      <div className="max-w-full overflow-x-auto pb-1">
        <TabsList variant="line" className="w-max">
          <TabsTrigger value="days" className="px-2.5">Day by day</TabsTrigger>
          <TabsTrigger value="events" className="px-2.5">Level events ({detail.events.length})</TabsTrigger>
          <TabsTrigger value="reports" className="px-2.5">Violation reports ({detail.reports.length})</TabsTrigger>
          <TabsTrigger value="remarks" className="px-2.5">Remarks ({timeline.length})</TabsTrigger>
          <TabsTrigger value="certification" className="px-2.5">Certification</TabsTrigger>
        </TabsList>
      </div>
      <TabsContent value="days" className="min-w-0 pt-3"><DayByDayTab enrolmentId={detail.trainee.enrolmentId} /></TabsContent>
      <TabsContent value="events" className="min-w-0 pt-3"><LevelEventsTab events={detail.events} /></TabsContent>
      <TabsContent value="reports" className="min-w-0 pt-3"><TraineeReportsTab reports={detail.reports} canRaise={canRaise} onRaise={onRaise} /></TabsContent>
      <TabsContent value="remarks" className="min-w-0 pt-3">
        <RemarksTab items={timeline} canAdd={canAddRemark} onAdd={onAddRemark} />
      </TabsContent>
      <TabsContent value="certification" className="min-w-0 pt-3"><CertificationTab detail={detail} /></TabsContent>
    </Tabs>
  );
}
