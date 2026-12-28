/**
 * A photo of a phone is larger than needed, and slow to send. Anything that is not a picture, or that this browser
 * cannot read, stays as it is, and the server judges it.
 */
export async function shrinkImage(file: File, maxSide: number, maxBytes: number): Promise<Blob> {
    if (!file.type.startsWith('image/') || file.size <= maxBytes) {
        return file;
    }

    try {
        const picture = await createImageBitmap(file, { imageOrientation: 'from-image' });
        const scale = Math.min(1, maxSide / Math.max(picture.width, picture.height));
        const canvas = document.createElement('canvas');
        canvas.width = Math.round(picture.width * scale);
        canvas.height = Math.round(picture.height * scale);
        const context = canvas.getContext('2d');
        // JPEG has no transparency
        context.fillStyle = '#fff';
        context.fillRect(0, 0, canvas.width, canvas.height);
        context.drawImage(picture, 0, 0, canvas.width, canvas.height);
        picture.close();
        const smaller = await new Promise<Blob | null>((done) => canvas.toBlob(done, 'image/jpeg', 0.85));
        return smaller && smaller.size < file.size ? smaller : file;
    } catch {
        return file;
    }
}
