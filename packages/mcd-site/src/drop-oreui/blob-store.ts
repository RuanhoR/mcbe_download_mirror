/** 4MB 切片写 IndexedDB，内存里只留当前切片；不支持时退回内存。 */
const DB_NAME = 'mcd-drop-oreui';
const STORE = 'chunks';
export const CHUNK_SIZE = 4 * 1024 * 1024;

interface ChunkRecord {
	key: string;
	blob: Blob;
}

let dbPromise: Promise<IDBDatabase> | undefined;

function openDb(): Promise<IDBDatabase> {
	if (dbPromise) return dbPromise;
	dbPromise = new Promise((resolve, reject) => {
		const request = indexedDB.open(DB_NAME, 1);
		request.onupgradeneeded = () => {
			if (!request.result.objectStoreNames.contains(STORE)) {
				request.result.createObjectStore(STORE, { keyPath: 'key' });
			}
		};
		request.onsuccess = () => resolve(request.result);
		request.onerror = () => reject(request.error);
	});
	return dbPromise;
}

function asPart(bytes: Uint8Array): BlobPart {
	return bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer;
}

export interface SpillBuffer {
	id: string;
	readonly size: number;
	append: (bytes: Uint8Array) => Promise<void>;
	toBlob: () => Promise<Blob>;
	discard: () => Promise<void>;
}

export async function createSpillBuffer(): Promise<SpillBuffer> {
	const id = crypto.randomUUID();
	let memoryChunks: Blob[] | undefined;
	let db: IDBDatabase | undefined;
	try {
		db = await openDb();
	} catch {
		memoryChunks = [];
	}

	let index = 0;
	let size = 0;
	return {
		id,
		get size() {
			return size;
		},
		async append(bytes: Uint8Array) {
			if (bytes.byteLength === 0) return;
			const chunk = new Blob([asPart(bytes)], { type: 'application/octet-stream' });
			const key = `${id}:${index.toString().padStart(10, '0')}`;
			index += 1;
			size += bytes.byteLength;
			if (db) {
				await new Promise<void>((resolve, reject) => {
					const tx = db!.transaction(STORE, 'readwrite');
					tx.objectStore(STORE).put({ key, blob: chunk } satisfies ChunkRecord);
					tx.oncomplete = () => resolve();
					tx.onerror = () => reject(tx.error);
				});
			} else {
				memoryChunks!.push(chunk);
			}
		},
		async toBlob() {
			if (!db) return new Blob(memoryChunks!, { type: 'application/octet-stream' });
			const records = await new Promise<ChunkRecord[]>((resolve, reject) => {
				const request = db!.transaction(STORE, 'readonly')
					.objectStore(STORE)
					.getAll(IDBKeyRange.bound(`${id}:`, `${id}:~`));
				request.onsuccess = () => resolve(request.result as ChunkRecord[]);
				request.onerror = () => reject(request.error);
			});
			return new Blob(records.map((record) => record.blob), { type: 'application/octet-stream' });
		},
		async discard() {
			if (!db) {
				memoryChunks = [];
				return;
			}
			await new Promise<void>((resolve, reject) => {
				const tx = db!.transaction(STORE, 'readwrite');
				const cursor = tx.objectStore(STORE).openCursor(IDBKeyRange.bound(`${id}:`, `${id}:~`));
				cursor.onsuccess = () => {
					const item = cursor.result;
					if (item) {
						item.delete();
						item.continue();
					}
				};
				tx.oncomplete = () => resolve();
				tx.onerror = () => reject(tx.error);
			});
		},
	};
}
