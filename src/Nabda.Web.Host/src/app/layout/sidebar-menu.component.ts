import { ChangeDetectorRef, Component, computed, DestroyRef, Injector, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AppComponentBase } from '@shared/app-component-base';
import { LayoutStoreService } from '@shared/layout/layout-store.service';
import { Router, RouterEvent, NavigationEnd, PRIMARY_OUTLET, RouterLink } from '@angular/router';
import { BehaviorSubject, fromEvent } from 'rxjs';
import { filter } from 'rxjs/operators';
import { MenuItem } from '@shared/layout/menu-item';
import { NgTemplateOutlet } from '@angular/common';
import { CollapseDirective } from 'ngx-bootstrap/collapse';

@Component({
    selector: 'sidebar-menu',
    templateUrl: './sidebar-menu.component.html',
    standalone: true,
    imports: [NgTemplateOutlet, RouterLink, CollapseDirective],
})
export class SidebarMenuComponent extends AppComponentBase implements OnInit {
    menuItems: MenuItem[];
    menuItemsMap: { [key: number]: MenuItem } = {};
    activatedMenuItems: MenuItem[] = [];
    routerEvents: BehaviorSubject<RouterEvent> = new BehaviorSubject(undefined);
    homeRoute = '/app/home';
    favoriteRoutes = signal<ReadonlySet<string>>(new Set<string>());
    favoriteItems = computed(() => this.links.filter((item) => this.favoriteRoutes().has(item.route)));
    private links: MenuItem[] = [];

    constructor(
        injector: Injector,
        private router: Router,
        private cd: ChangeDetectorRef,
        private destroyRef: DestroyRef,
        private layoutStore: LayoutStoreService
    ) {
        super(injector);
    }

    private get favoritesKey(): string {
        return `nabda.menuFavorites.${this.appSession.tenantId ?? 'host'}.${this.appSession.userId ?? 'anonymous'}`;
    }

    ngOnInit(): void {
        this.menuItems = this.getMenuItems();
        this.patchMenuItems(this.menuItems);
        this.links = this.getVisibleLinks(this.menuItems);
        this.favoriteRoutes.set(this.readFavorites());
        // Another tab changed the favorites (a null key means storage was cleared)
        fromEvent<StorageEvent>(window, 'storage')
            .pipe(
                filter((event) => event.key === null || event.key === this.favoritesKey),
                takeUntilDestroyed(this.destroyRef)
            )
            .subscribe(() => this.favoriteRoutes.set(this.readFavorites()));

        // The first navigation has usually ended before this component exists
        this.activateCurrentUrl(this.router.url);
        this.router.events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe((event: NavigationEnd) => {
            this.activateCurrentUrl(event.url);
            this.cd.markForCheck();
            // On small screens the menu covers the page. true hides it
            if (window.innerWidth < 992) {
                this.layoutStore.setSidebarExpanded(true);
            }
        });
    }

    activateCurrentUrl(url: string): void {
        const currentUrl = url !== '/' ? url : this.homeRoute;
        const primaryUrlSegmentGroup = this.router.parseUrl(currentUrl).root.children[PRIMARY_OUTLET];
        if (primaryUrlSegmentGroup) {
            this.activateMenuItems('/' + primaryUrlSegmentGroup.toString());
        }
    }

    getMenuItems(): MenuItem[] {
        return [
            new MenuItem(this.l('Dashboard'), '/app/home', 'fas fa-home'),
            new MenuItem(this.l('TodayQueue'), '/app/queue', 'fas fa-list-ol', 'Clinic.Queue'),
            new MenuItem(
                this.l('Appointments'),
                '/app/appointments',
                'fas fa-calendar-alt',
                'Clinic.Appointments.View'
            ),
            new MenuItem(this.l('Patients'), '/app/patients', 'fas fa-user-injured', 'Clinic.Patients.View'),
            new MenuItem(this.l('MonthlyReport'), '/app/report', 'fas fa-chart-bar', 'Clinic.Reports'),
            new MenuItem(this.l('ClinicSetup'), '', 'fas fa-cog', null, [
                new MenuItem(
                    this.l('Branches'),
                    '/app/setup/branches',
                    'fas fa-map-marker-alt',
                    'Clinic.Branches',
                    null,
                    true
                ),
                new MenuItem(
                    this.l('Services'),
                    '/app/setup/services',
                    'fas fa-stethoscope',
                    'Clinic.Services',
                    null,
                    true
                ),
                new MenuItem(this.l('WorkingHours'), '/app/setup/hours', 'fas fa-clock', 'Clinic.Schedule', null, true),
                new MenuItem(this.l('MyPage'), '/app/setup/page', 'fas fa-qrcode', 'Clinic.Branches', null, true),
                new MenuItem(this.l('Staff'), '/app/setup/staff', 'fas fa-user-friends', 'Clinic.Staff'),
                new MenuItem(this.l('BookingSettings'), '/app/setup/booking', 'fas fa-sliders-h', 'Clinic.Settings'),
                new MenuItem(
                    this.l('Subscription'),
                    '/app/setup/subscription',
                    'fas fa-credit-card',
                    'Clinic.Subscription'
                ),
            ]),
            new MenuItem(this.l('Roles'), '/app/roles', 'fas fa-theater-masks', 'Pages.Roles'),
            new MenuItem(this.l('Tenants'), '/app/tenants', 'fas fa-user-md', 'Pages.Tenants'),
            new MenuItem(this.l('Users'), '/app/users', 'fas fa-users', 'Pages.Users'),
        ];
    }

    patchMenuItems(items: MenuItem[], parentId?: number): void {
        items.forEach((item: MenuItem, index: number) => {
            item.id = parentId ? Number(parentId + '' + (index + 1)) : index + 1;
            if (parentId) {
                item.parentId = parentId;
            }
            if (parentId || item.children) {
                this.menuItemsMap[item.id] = item;
            }
            if (item.children) {
                this.patchMenuItems(item.children, item.id);
            }
        });
    }

    activateMenuItems(url: string): void {
        this.deactivateMenuItems(this.menuItems);
        this.activatedMenuItems = [];
        const foundedItems = this.findMenuItemsByUrl(url, this.menuItems);
        foundedItems.forEach((item) => {
            this.activateMenuItem(item);
        });
    }

    deactivateMenuItems(items: MenuItem[]): void {
        items.forEach((item: MenuItem) => {
            item.isActive = false;
            item.isCollapsed = true;
            if (item.children) {
                this.deactivateMenuItems(item.children);
            }
        });
    }

    findMenuItemsByUrl(url: string, items: MenuItem[], foundedItems: MenuItem[] = []): MenuItem[] {
        items.forEach((item: MenuItem) => {
            if (item.route === url) {
                foundedItems.push(item);
            } else if (item.children) {
                this.findMenuItemsByUrl(url, item.children, foundedItems);
            }
        });
        return foundedItems;
    }

    activateMenuItem(item: MenuItem): void {
        item.isActive = true;
        if (item.children) {
            item.isCollapsed = false;
        }
        this.activatedMenuItems.push(item);
        if (item.parentId) {
            this.activateMenuItem(this.menuItemsMap[item.parentId]);
        }
    }

    isMenuItemVisible(item: MenuItem): boolean {
        if (item.children) {
            return item.children.some((child) => this.isMenuItemVisible(child));
        }
        if (item.forApplicant && this.appSession.isApplicant) {
            return true;
        }
        if (!item.permissionName) {
            return true;
        }
        return this.permission.isGranted(item.permissionName);
    }

    toggleFavorite(item: MenuItem): void {
        const routes = new Set(this.favoriteRoutes());
        if (!routes.delete(item.route)) {
            routes.add(item.route);
        }
        this.favoriteRoutes.set(routes);
        try {
            localStorage.setItem(this.favoritesKey, JSON.stringify([...routes]));
        } catch {
            // Storage blocked or full: favorites last for this page only
        }
    }

    private readFavorites(): Set<string> {
        try {
            const routes = JSON.parse(localStorage.getItem(this.favoritesKey));
            return new Set<string>(Array.isArray(routes) ? routes.filter((r) => typeof r === 'string') : []);
        } catch {
            return new Set<string>();
        }
    }

    private getVisibleLinks(items: MenuItem[], links: MenuItem[] = []): MenuItem[] {
        items
            .filter((item) => this.isMenuItemVisible(item))
            .forEach((item) => {
                if (item.children) {
                    this.getVisibleLinks(item.children, links);
                } else if (item.route) {
                    links.push(item);
                }
            });
        return links;
    }
}
