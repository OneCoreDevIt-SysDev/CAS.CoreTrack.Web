import { Fragment, useState, type MouseEvent } from "react";
import { NavLink, matchPath, useLocation, useMatch } from "react-router-dom";
import {
  IconAdjustments,
  IconAlertTriangle,
  IconCalendarCheck,
  IconChartBar,
  IconChevronRight,
  IconClipboardCheck,
  IconFileText,
  IconFolder,
  IconLayoutDashboard,
  IconLayoutSidebarLeftCollapse,
  IconLayoutSidebarLeftExpand,
  IconMessages,
  IconPackage,
  IconSettings,
  IconSpeakerphone,
  IconStar,
  IconTags,
  IconTargetArrow,
  type Icon,
} from "@tabler/icons-react";
import { useMenus, type UserSystemMenu } from "@app/providers/MenuProvider";
import { CoreMark } from "@shared/components/common/CoreMark";
import { Tooltip, TooltipContent, TooltipTrigger } from "@shared/components/ui/tooltip";
import { CoreTrackLockup } from "@shared/coretrack/components/CoreTrackLockup";
import { hrModeMenus, useIsHrMode } from "@shared/coretrack/lib/hrMode";
import {
  Collapsible,
  CollapsibleContent,
  CollapsibleTrigger,
} from "@shared/components/ui/collapsible";
import {
  Sidebar as SidebarRoot,
  SidebarContent,
  SidebarFooter,
  SidebarGroup,
  SidebarGroupContent,
  SidebarGroupLabel,
  SidebarHeader,
  SidebarMenu,
  SidebarMenuAction,
  SidebarMenuButton,
  SidebarMenuItem,
  SidebarMenuSub,
  SidebarMenuSubButton,
  SidebarMenuSubItem,
  SidebarSeparator,
  useSidebar,
} from "@shared/components/ui/sidebar";

/** The server stores an icon name; map it to a component, defaulting rather than crashing. */
const ICONS: Record<string, Icon> = { tags: IconTags, package: IconPackage, settings: IconSettings };

/**
 * The seed (App_Menus_And_Grants.sql) leaves most CoreTrack icons NULL, so the routes it
 * defines get one here; without them the collapsed rail would be a column of identical icons.
 * A server-set icon name still wins. A module group's pages carry no icon of their own (the group
 * has it), so "/scorecards", "/performance-evaluations", "/coaching", "/pips", "/violation-reports" and "/policies" are
 * deliberately absent.
 */
const ICONS_BY_PATH: Record<string, Icon> = {
  "/": IconLayoutDashboard,
  "#scorecard": IconClipboardCheck,
  "#performance-evaluation": IconStar,
  "#coaching": IconMessages,
  "#pip": IconTargetArrow,
  "#violation-reports": IconAlertTriangle,
  "#policies": IconFileText,
  "/file-manager": IconFolder,
  "/sfr3-analytics": IconChartBar,
  "/trainee-attendance": IconCalendarCheck,
  "/announcements": IconSpeakerphone,
  "/system-settings": IconAdjustments,
};

/**
 * The one selection rule: a rounded rectangle; the selected item gets a light red tint,
 * red text and a faint red outline. Dark mode uses the sidebar's lighter red so the
 * text keeps AA contrast.
 */
const SELECTABLE =
  "rounded-md border border-transparent data-active:border-primary/25 data-active:bg-primary/10 data-active:text-primary data-active:hover:bg-primary/15 data-active:hover:text-primary dark:data-active:border-sidebar-primary/30 dark:data-active:bg-sidebar-primary/10 dark:data-active:text-sidebar-primary dark:data-active:hover:text-sidebar-primary";

/**
 * end:false so a parent stays highlighted while one of its children is open. "/" would
 * then match every route, so the Dashboard row matches exactly.
 */
function useIsActive(path: string): boolean {
  return useMatch({ path, end: path === "/" }) !== null;
}

/**
 * The sibling to highlight: the deepest route matching the URL. Scorecard's pages nest
 * (/scorecards, /scorecards/new), so a plain prefix match would light Dashboard on Data Entry too.
 * A detail page (/scorecards/61) still lights Dashboard, the list it was opened from.
 */
function deepestMatch(menus: readonly UserSystemMenu[], pathname: string): string | undefined {
  return menus
    .map((m) => m.path)
    .filter((path) => !path.startsWith("#") && matchPath({ path, end: path === "/" }, pathname) !== null)
    .sort((a, b) => b.length - a.length)[0];
}

/** True when the URL is one of this row's pages or any page below it. */
function containsRoute(menu: UserSystemMenu, pathname: string): boolean {
  if (!menu.path.startsWith("#") && matchPath({ path: menu.path, end: menu.path === "/" }, pathname)) return true;
  return menu.subMenus.some((child) => containsRoute(child, pathname));
}

/** Section rows (IsParent, path "#…") are headers, never links. */
function isSection(menu: UserSystemMenu): boolean {
  return menu.isParent === true || menu.path.startsWith("#");
}

interface MenuBlock {
  key: string;
  label?: string;
  items: UserSystemMenu[];
}

/**
 * Sections become labelled groups in API order. A top-level page with no section (its
 * parent not granted, or an older flat menu) still renders, in an unlabelled group, so a
 * misconfigured row stays reachable. A section with nothing granted under it is skipped.
 */
function toBlocks(menus: UserSystemMenu[]): MenuBlock[] {
  const blocks: MenuBlock[] = [];
  for (const menu of menus) {
    if (isSection(menu)) {
      if (menu.subMenus.length) blocks.push({ key: `s${menu.menuId}`, label: menu.menuName, items: menu.subMenus });
      continue;
    }
    const last = blocks.at(-1);
    if (last && last.label === undefined) last.items.push(menu);
    else blocks.push({ key: `p${menu.menuId}`, items: [menu] });
  }
  return blocks;
}

/** Closes the phone sheet once a page is picked; a no-op on desktop. */
function useCloseOnNavigate(): () => void {
  const { isMobile, setOpenMobile } = useSidebar();
  return () => {
    if (isMobile) setOpenMobile(false);
  };
}

/**
 * Submenus recurse through this component, so a third level still renders
 * rather than silently flattening.
 */
function SubMenuItem({ menu, isActive }: { menu: UserSystemMenu; isActive: boolean }) {
  const SubIcon = ICONS[menu.icon ?? ""] ?? ICONS_BY_PATH[menu.path];
  const { pathname } = useLocation();
  const activeChild = deepestMatch(menu.subMenus, pathname);
  const close = useCloseOnNavigate();

  return (
    <SidebarMenuSubItem>
      {/* The icon is a direct child of the button, which is where the primitive
          sizes and colours it; wrapping it in a span would skip that. */}
      <SidebarMenuSubButton asChild size="sm" isActive={isActive} className={SELECTABLE}>
        <NavLink to={menu.path} end onClick={close}>
          {SubIcon && <SubIcon />}
          <span>{menu.menuName}</span>
        </NavLink>
      </SidebarMenuSubButton>
      {menu.subMenus.length > 0 && (
        <SidebarMenuSub>
          {menu.subMenus.map((submenu) => (
            <SubMenuItem key={submenu.menuId} menu={submenu} isActive={submenu.path === activeChild} />
          ))}
        </SidebarMenuSub>
      )}
    </SidebarMenuSubItem>
  );
}

/**
 * A module group with no page of its own ("#scorecard"): the whole row expands and collapses.
 * It opens itself when the URL moves to one of its pages (e.g. from Home's My records link),
 * and in the collapsed icon rail a click widens the sidebar so the pages can be picked.
 */
function MenuGroup({ menu, icon: GroupIcon }: { menu: UserSystemMenu; icon: Icon }) {
  const { pathname } = useLocation();
  const { state, setOpen: setSidebarOpen } = useSidebar();
  const isActive = containsRoute(menu, pathname);
  const activeChild = deepestMatch(menu.subMenus, pathname);
  const [open, setOpen] = useState(isActive);
  // Open on entering one of the group's pages; leaving it keeps whatever the user chose.
  // Adjusted during render, not in an effect (react.dev: "you might not need an effect").
  const [wasActive, setWasActive] = useState(isActive);
  if (isActive !== wasActive) {
    setWasActive(isActive);
    if (isActive) setOpen(true);
  }

  const onClick = (event: MouseEvent) => {
    if (state !== "collapsed") return;
    event.preventDefault(); // stops the trigger toggling; open both instead
    setSidebarOpen(true);
    setOpen(true);
  };

  return (
    <Collapsible asChild open={open} onOpenChange={setOpen} className="group/collapsible">
      <SidebarMenuItem>
        <CollapsibleTrigger asChild>
          <SidebarMenuButton isActive={isActive} tooltip={menu.menuName} className={SELECTABLE} onClick={onClick}>
            <GroupIcon />
            <span>{menu.menuName}</span>
            <IconChevronRight className="ml-auto transition-transform group-data-[state=open]/collapsible:rotate-90" />
          </SidebarMenuButton>
        </CollapsibleTrigger>
        <CollapsibleContent>
          <SidebarMenuSub>
            {menu.subMenus.map((submenu) => (
              <SubMenuItem key={submenu.menuId} menu={submenu} isActive={submenu.path === activeChild} />
            ))}
          </SidebarMenuSub>
        </CollapsibleContent>
      </SidebarMenuItem>
    </Collapsible>
  );
}

function MenuItem({ menu }: { menu: UserSystemMenu }) {
  const MenuIcon = ICONS[menu.icon ?? ""] ?? ICONS_BY_PATH[menu.path] ?? IconLayoutDashboard;
  const isActive = useIsActive(menu.path);
  const { pathname } = useLocation();
  const close = useCloseOnNavigate();
  const hasChildren = menu.subMenus.length > 0;

  if (hasChildren && menu.path.startsWith("#")) return <MenuGroup menu={menu} icon={MenuIcon} />;
  const activeChild = deepestMatch(menu.subMenus, pathname);

  // SidebarMenuButton renders the anchor itself via asChild, so NavLink goes
  // inside it. Wrapping it instead nests one anchor in another and leaves
  // isActive on the wrapper, where the button's active styling never sees it.
  const button = (
    <SidebarMenuButton asChild isActive={isActive} tooltip={menu.menuName} className={SELECTABLE}>
      <NavLink to={menu.path} end={menu.path === "/"} onClick={close}>
        <MenuIcon />
        <span>{menu.menuName}</span>
      </NavLink>
    </SidebarMenuButton>
  );

  if (!hasChildren) return <SidebarMenuItem>{button}</SidebarMenuItem>;

  return (
    // defaultOpen when a child route is active, so a deep link does not land
    // the user on a page whose menu group is collapsed.
    <Collapsible asChild defaultOpen={isActive} className="group/collapsible">
      <SidebarMenuItem>
        {button}
        <CollapsibleTrigger asChild>
          <SidebarMenuAction className="rounded-full data-[state=open]:rotate-90">
            <IconChevronRight />
            <span className="sr-only">Toggle {menu.menuName}</span>
          </SidebarMenuAction>
        </CollapsibleTrigger>
        <CollapsibleContent>
          <SidebarMenuSub>
            {menu.subMenus.map((submenu) => (
              <SubMenuItem key={submenu.menuId} menu={submenu} isActive={submenu.path === activeChild} />
            ))}
          </SidebarMenuSub>
        </CollapsibleContent>
      </SidebarMenuItem>
    </Collapsible>
  );
}

/**
 * The header row, which also owns the collapse control, so the Header's trigger is mobile-only.
 * (Same pattern as the IT Portal's SidebarBrand.)
 *
 * Expanded: the CoreTrack lockup and a muted collapse button that darkens on hover.
 * Collapsed: the mark alone, which on hover or focus swaps for an expand icon and expands on
 * click. The rail is too narrow for a second control, so the mark doubles as it.
 *
 * Which half shows is decided by `group-data-[collapsible=icon]`, not by `useSidebar().state`.
 * `state` follows the desktop open flag even inside the mobile Sheet, so gating on it would draw
 * the collapsed rail inside a full-width sheet; `data-collapsible` only exists on the desktop
 * wrapper, so the CSS gate cannot.
 */
function SidebarBrand() {
  const { toggleSidebar } = useSidebar();

  return (
    <div className="flex h-full items-center gap-2 pr-2 pl-4 group-data-[collapsible=icon]:justify-center group-data-[collapsible=icon]:px-0">
      <Tooltip>
        <TooltipTrigger asChild>
          <button
            type="button"
            onClick={toggleSidebar}
            aria-label="Expand sidebar"
            className="group/brand relative hidden size-8 cursor-pointer items-center justify-center rounded-md outline-none hover:bg-sidebar-accent focus-visible:ring-2 focus-visible:ring-sidebar-ring group-data-[collapsible=icon]:flex"
          >
            <CoreMark
              decorative
              className="size-6 text-sidebar-primary transition-opacity group-hover/brand:opacity-0 group-focus-visible/brand:opacity-0"
            />
            <IconLayoutSidebarLeftExpand className="absolute size-4 text-sidebar-foreground opacity-0 transition-opacity group-hover/brand:opacity-100 group-focus-visible/brand:opacity-100" />
          </button>
        </TooltipTrigger>
        <TooltipContent side="right">Expand sidebar</TooltipContent>
      </Tooltip>

      <CoreTrackLockup className="flex-1 group-data-[collapsible=icon]:hidden" />
      <Tooltip>
        <TooltipTrigger asChild>
          <button
            type="button"
            onClick={toggleSidebar}
            aria-label="Collapse sidebar"
            className="ml-auto flex size-7 shrink-0 cursor-pointer items-center justify-center rounded-md text-muted-foreground/60 outline-none transition-colors hover:bg-sidebar-accent hover:text-sidebar-foreground focus-visible:ring-2 focus-visible:ring-sidebar-ring group-data-[collapsible=icon]:hidden"
          >
            <IconLayoutSidebarLeftCollapse className="size-4" />
          </button>
        </TooltipTrigger>
        <TooltipContent side="right">Collapse sidebar</TooltipContent>
      </Tooltip>
    </div>
  );
}

export function Sidebar() {
  const { menus: granted } = useMenus();
  // HR view-only mode (BR-PEV-011): only Performance Evaluation → Dashboard and My Records.
  const hrMode = useIsHrMode();
  const menus = hrMode ? hrModeMenus(granted) : granted;

  return (
    // Override the token rather than adding bg-white: the primitive paints
    // bg-sidebar on the fixed panel, the mobile sheet and the inner container,
    // so a single class would leave the others on the old shade.
    <SidebarRoot
      collapsible="icon"
      className="[--sidebar:var(--color-white)] dark:[--sidebar:var(--color-neutral-950)]"
    >
      {/* h-14 sits on this element, the same one that carries the border, so it
          boxes to exactly the Header's height; with the height on the inner div
          instead the wrapper came out a border taller. gap-2 is cleared too, so
          it cannot add space around the single child. */}
      <SidebarHeader className="h-14 shrink-0 gap-0 border-b p-0">
        <SidebarBrand />
      </SidebarHeader>
      <SidebarContent className="gap-0 py-1">
        {toBlocks(menus).map((block, index) => (
          <Fragment key={block.key}>
            {/* Between sections only: none above the first, none above the footer. The inset matches
                the group's padding so the line spans the item boxes. data-horizontal:w-auto replaces
                the base Separator's data-horizontal:w-full: that variant is emitted after the
                primitive's plain w-auto at equal specificity, so it would win and push the line past
                the sidebar's edge once the margins apply. */}
            {index > 0 && (
              <SidebarSeparator className="mx-3 my-1 data-horizontal:w-auto group-data-[collapsible=icon]:mx-2" />
            )}
            <SidebarGroup className="px-3 py-1 group-data-[collapsible=icon]:px-2">
              {block.label && (
                <SidebarGroupLabel className="h-7 font-semibold tracking-wide uppercase">{block.label}</SidebarGroupLabel>
              )}
              <SidebarGroupContent>
                <SidebarMenu>
                  {block.items.map((menu) => (
                    <MenuItem key={menu.menuId} menu={menu} />
                  ))}
                </SidebarMenu>
              </SidebarGroupContent>
            </SidebarGroup>
          </Fragment>
        ))}
      </SidebarContent>
      <SidebarFooter>
        <div className="px-2 py-1 text-xs text-muted-foreground group-data-[collapsible=icon]:hidden">
          v{__APP_VERSION__}
        </div>
      </SidebarFooter>
    </SidebarRoot>
  );
}
