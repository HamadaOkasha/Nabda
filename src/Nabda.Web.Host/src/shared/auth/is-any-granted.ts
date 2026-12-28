import { PermissionCheckerService } from 'abp-ng2-module';

/** Whether the user has the permission, or at least one of several. */
export function isAnyGranted(checker: PermissionCheckerService, permissions: string | string[]): boolean {
    return [permissions].flat().some((permission) => checker.isGranted(permission));
}
