export class AppConsts {
    static remoteServiceBaseUrl: string;
    static appBaseUrl: string;
    /** Where patients book. Empty if the configuration does not say. */
    static publicSiteUrl = '';

    static readonly timeZone = 'Africa/Cairo';

    static appBaseHref: string; // returns angular's base-href parameter value if used during the publish

    static localeMappings: any = [];

    static readonly userManagement = {
        defaultAdminUserName: 'admin',
    };

    static readonly localization = {
        defaultLocalizationSourceName: 'Nabda',
    };

    static readonly authorization = {
        encryptedAuthTokenName: 'enc_auth_token',
    };

    /** The bare base address is the public site when the API serves the client, so the portal never goes there. */
    static get loginUrl(): string {
        return `${AppConsts.appBaseUrl.replace(/\/$/, '')}/account/login`;
    }

    /** Null if it is not known, or if it is this very address, which would go round in circles. */
    static get publicHomeUrl(): string | null {
        const site = AppConsts.publicSiteUrl.replace(/\/$/, '');
        const language = document.documentElement.lang === 'en' ? 'en' : 'ar';
        return site && new URL(site).origin !== location.origin ? `${site}/${language}` : null;
    }

    static get homeUrl(): string {
        return `${AppConsts.appBaseUrl.replace(/\/$/, '')}/app/home`;
    }
}
