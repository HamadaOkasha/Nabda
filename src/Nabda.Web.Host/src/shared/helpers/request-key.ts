/** Whether nobody knows if the server did the request. Then only sending the same again is safe. */
export function isAnswerLost(error: { status?: number }): boolean {
    return [0, 502, 503, 504].includes(error?.status);
}

/**
 * The key that makes the server do a request once, however often it is sent. The same content keeps its key, so trying
 * again after a lost answer is safe. Other content is another request.
 */
export class RequestKey {
    private content = '';
    private key = '';

    for(content: object): string {
        const text = JSON.stringify(content);
        if (text !== this.content) {
            this.content = text;
            this.key = crypto.randomUUID();
        }
        return this.key;
    }
}
