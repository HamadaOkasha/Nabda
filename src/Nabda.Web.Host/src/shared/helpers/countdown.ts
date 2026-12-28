import { DestroyRef, inject, signal } from '@angular/core';

/** The seconds until something may be done again. Create it in a field initializer. */
export class Countdown {
    readonly seconds = signal(0);
    private timer: ReturnType<typeof setInterval>;

    constructor() {
        inject(DestroyRef).onDestroy(() => this.stop());
    }

    start(seconds: number): void {
        this.stop();
        // By the clock: timers sleep in a hidden tab
        const end = Date.now() + seconds * 1000;
        const tick = () => {
            this.seconds.set(Math.max(Math.ceil((end - Date.now()) / 1000), 0));
            if (this.seconds() === 0) {
                this.stop();
            }
        };
        this.timer = setInterval(tick, 1000);
        tick();
    }

    stop(): void {
        clearInterval(this.timer);
    }
}
