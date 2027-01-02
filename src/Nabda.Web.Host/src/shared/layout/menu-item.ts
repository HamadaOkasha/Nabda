export class MenuItem {
    id: number;
    parentId: number;
    label: string;
    route: string;
    icon: string;
    permissionName: string | string[];
    isActive?: boolean;
    isCollapsed = true;
    children: MenuItem[];
    /** The heading above it in the side menu, shared with the items beside it. */
    section?: string;

    constructor(
        label: string,
        route: string,
        icon: string,
        /** One of them is enough. */
        permissionName: string | string[] = null,
        children: MenuItem[] = null,
        /** Also for a doctor whose clinic is not open yet, who has no permissions. */
        public forApplicant = false
    ) {
        this.label = label;
        this.route = route;
        this.icon = icon;
        this.permissionName = permissionName;
        this.children = children;
    }
}
