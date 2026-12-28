import { DocumentStatus } from '@shared/service-proxies/service-proxies';

export const DOCUMENT_BADGES = {
    [DocumentStatus.Pending]: 'badge-info',
    [DocumentStatus.Accepted]: 'badge-success',
    [DocumentStatus.Rejected]: 'badge-danger',
    [DocumentStatus.Superseded]: 'badge-secondary',
};
