import { computed, DOCUMENT, inject, Injectable, signal } from '@angular/core';

const MUTED_KEY = 'nabda.callSoundOff';
/** Two notes, as a doorbell: hertz, and seconds from the start. */
const CHIME = [
    [659, 0],
    [523, 0.35],
];
const HOME_ACCENTS = ['ar-EG', 'en-US'];
const CHIME_LENGTH = 1100;
/** Some browsers never say that a voice has finished. */
const LONGEST_SPEECH = 10000;
/** A voice made on the internet can stay silent, without an error, when the connection is bad. */
const LONGEST_SILENCE = 4000;

/**
 * Calls a patient aloud: a chime, then the queue number if this computer has a voice in the language of the page. Never
 * the name: the whole waiting room hears it, and some voices of browsers are made on the internet.
 */
@Injectable({ providedIn: 'root' })
export class PatientCaller {
    /** The choice of this browser. */
    readonly muted = signal(readMuted());
    /** Browsers play nothing in a page before the first click in it. */
    readonly blocked = signal(navigator.userActivation?.hasBeenActive === false);
    readonly isOn = computed(() => !this.muted() && !this.blocked());

    private audio: AudioContext | undefined;
    private last = Promise.resolve();

    constructor() {
        inject(DOCUMENT).addEventListener('click', () => this.blocked.set(false));
        // The list of voices is empty until it has been asked for once
        window.speechSynthesis?.getVoices();
    }

    /** After the calls that are still sounding. */
    call(queueNumber: string): void {
        this.add(async () => {
            await this.chime();
            await this.say(queueNumber);
        });
    }

    /** For the button that turns the sound on and off. Turning it on can be heard. */
    toggle(): void {
        const isOn = this.isOn();
        this.blocked.set(false);
        this.muted.set(isOn);
        try {
            localStorage.setItem(MUTED_KEY, isOn ? '1' : '');
        } catch {
            // Storage is blocked: the choice lasts for this page
        }
        if (isOn) {
            window.speechSynthesis?.cancel();
        } else {
            this.add(() => this.chime());
        }
    }

    private add(play: () => Promise<void>): void {
        this.last = this.last
            .then(() => (this.isOn() ? play() : undefined))
            .catch((error) => console.warn('The call could not be heard', error));
    }

    private async chime(): Promise<void> {
        this.audio ??= new AudioContext();
        const { audio } = this;
        if (audio.state !== 'running') {
            await Promise.race([audio.resume(), wait(500)]);
        }
        // What is planned now would sound whenever the browser allows it, maybe long after the call
        if (audio.state !== 'running') {
            return;
        }
        for (const [frequency, delay] of CHIME) {
            const start = audio.currentTime + delay;
            const note = audio.createOscillator();
            const volume = audio.createGain();
            note.frequency.value = frequency;
            volume.gain.setValueAtTime(0.0001, start);
            volume.gain.exponentialRampToValueAtTime(0.5, start + 0.02);
            volume.gain.exponentialRampToValueAtTime(0.0001, start + 0.7);
            note.connect(volume).connect(audio.destination);
            note.start(start);
            note.stop(start + 0.7);
        }
        await wait(CHIME_LENGTH);
    }

    private async say(queueNumber: string): Promise<void> {
        // F1001, given without internet, is a letter and a number
        const number = queueNumber.replace(/^(\D+)/, '$1 ');
        const text = abp.localization.localize('CallSpeech', 'Nabda').replace('{0}', number);
        for (const voice of findVoices(abp.localization.currentLanguage.name)) {
            if (!this.isOn() || (await speak(text, voice))) {
                return;
            }
        }
    }
}

/** False if this voice could not say it. */
function speak(text: string, voice: SpeechSynthesisVoice): Promise<boolean> {
    const speech = new SpeechSynthesisUtterance(text);
    speech.voice = voice;
    speech.lang = voice.lang;
    // The voices of Windows itself are hard to follow at their own speed
    speech.rate = isNatural(voice) ? 1 : 0.9;
    return new Promise((resolve) => {
        const silence = setTimeout(() => {
            window.speechSynthesis.cancel();
            resolve(false);
        }, LONGEST_SILENCE);
        const finish = (isSaid: boolean) => {
            clearTimeout(silence);
            resolve(isSaid);
        };
        speech.onstart = () => {
            clearTimeout(silence);
            setTimeout(() => resolve(true), LONGEST_SPEECH);
        };
        speech.onend = () => finish(true);
        speech.onerror = () => finish(false);
        window.speechSynthesis.speak(speech);
    });
}

/** The voices of Edge that sound like a person. They need internet. */
function isNatural(voice: SpeechSynthesisVoice): boolean {
    return /natural/i.test(voice.name);
}

/** The best one, and one of this computer in case the best one needs internet that is not there. */
function findVoices(language: string): SpeechSynthesisVoice[] {
    const voices = (window.speechSynthesis?.getVoices() ?? []).filter((voice) =>
        voice.lang.toLowerCase().startsWith(language.slice(0, 2))
    );
    // A natural voice from another country is better than a robot from this one
    const score = (voice: SpeechSynthesisVoice) =>
        (isNatural(voice) ? 2 : 0) + (HOME_ACCENTS.includes(voice.lang.replace('_', '-')) ? 1 : 0);
    const best = [...voices].sort((a, b) => score(b) - score(a))[0];
    const local = voices.find((voice) => voice.localService);
    const choices = navigator.onLine ? [best, local] : [local];
    return [...new Set(choices)].filter((voice) => !!voice);
}

function wait(milliseconds: number): Promise<void> {
    return new Promise((resolve) => setTimeout(resolve, milliseconds));
}

function readMuted(): boolean {
    try {
        return !!localStorage.getItem(MUTED_KEY);
    } catch {
        return false;
    }
}
