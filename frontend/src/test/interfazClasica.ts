// Banco de pruebas de la interfaz clásica (src/AlxorCore.Api/wwwroot/index.html).
//
// Carga el index.html real en un iframe del jsdom de vitest (que ejecuta scripts) y sustituye la red
// por respuestas preparadas en cada prueba. Así se pulsan los botones de verdad: el onclick inline se
// compila y resuelve la función global igual que en el navegador, y se comprueba qué ruta se pide y
// qué modal se abre.
import html from "../../../src/AlxorCore.Api/wwwroot/index.html?raw";

export const codigoInterfazClasica: string = html;

export interface Peticion {
  url: string;
  metodo: string;
  cuerpo: unknown;
}

export interface RespuestaFalsa {
  estado?: number;
  cuerpo?: unknown;
  tipo?: string;
  /** Cabeceras de la respuesta además de Content-Type (p. ej. X-Avisos). */
  cabeceras?: Record<string, string>;
}

type Responder = RespuestaFalsa | ((p: Peticion) => RespuestaFalsa);

// Ventana del iframe con las funciones globales de la interfaz clásica.
export type VentanaClasica = Window & typeof globalThis & Record<string, any>;

export interface InterfazClasica {
  win: VentanaClasica;
  doc: Document;
  peticiones: Peticion[];
  /** URL abiertas en una pestaña nueva (window.open). */
  pestanas: string[];
  /** Mensajes mostrados con confirm(). */
  confirmaciones: string[];
  /** Errores de script no capturados dentro de la interfaz (p. ej. un onclick que no compila). */
  errores: string[];
  /** Respuesta para una ruta (sin la query) o para las que cumplan la expresión. */
  responder(ruta: string | RegExp, r: Responder): void;
  /** Ejecuta código en el ámbito global de la interfaz (ve sus let/const de primer nivel). */
  ejecutar(codigo: string): unknown;
  /** Simula una sesión iniciada en una empresa. */
  iniciarSesion(): void;
  tituloModal(): string;
  modalAbierto(): boolean;
  textoToast(): string;
  /** Botón visible cuyo texto (sin espacios sobrantes) es exactamente el indicado. */
  boton(texto: string, dentro?: ParentNode): HTMLButtonElement;
  /** Deja que terminen las promesas y temporizadores pendientes. */
  esperar(): Promise<void>;
  cerrar(): void;
}

export function cargarInterfazClasica(): InterfazClasica {
  const iframe = document.createElement("iframe");
  document.body.appendChild(iframe);
  const win = iframe.contentWindow as VentanaClasica;
  const doc = iframe.contentDocument as Document;

  const peticiones: Peticion[] = [];
  const pestanas: string[] = [];
  const confirmaciones: string[] = [];
  const errores: string[] = [];
  const respuestas: { ruta: string | RegExp; r: Responder }[] = [];

  win.addEventListener("error", (e: ErrorEvent) => errores.push(String(e.message || e.error)));
  doc.open();
  doc.write(codigoInterfazClasica);
  doc.close();

  // La red y las APIs del navegador que jsdom no trae se sustituyen tras cargar: el arranque sin sesión
  // no hace peticiones.
  win.fetch = (async (entrada: string, opciones?: RequestInit) => {
    const url = String(entrada);
    const metodo = (opciones?.method ?? "GET").toUpperCase();
    let cuerpo: unknown = undefined;
    if (typeof opciones?.body === "string") {
      try {
        cuerpo = JSON.parse(opciones.body);
      } catch {
        cuerpo = opciones.body;
      }
    }
    const p: Peticion = { url, metodo, cuerpo };
    peticiones.push(p);
    const ruta = url.split("?")[0];
    const encontrada = [...respuestas]
      .reverse()
      .find((x) => (typeof x.ruta === "string" ? x.ruta === ruta : x.ruta.test(url)));
    const r = encontrada ? (typeof encontrada.r === "function" ? encontrada.r(p) : encontrada.r) : {};
    const estado = r.estado ?? 200;
    const tipo = r.tipo ?? "application/json";
    const datos = r.cuerpo === undefined ? [] : r.cuerpo;
    const texto = typeof datos === "string" ? datos : JSON.stringify(datos);
    return {
      ok: estado >= 200 && estado < 300,
      status: estado,
      headers: {
        get: (h: string) =>
          h.toLowerCase() === "content-type" ? tipo : (Object.entries(r.cabeceras ?? {}).find(([k]) => k.toLowerCase() === h.toLowerCase())?.[1] ?? null),
      },
      json: async () => JSON.parse(texto),
      text: async () => texto,
      blob: async () => new win.Blob([texto], { type: tipo }),
    };
  }) as unknown as typeof fetch;
  win.open = ((url?: string | URL) => {
    pestanas.push(String(url));
    return null;
  }) as typeof window.open;
  win.confirm = (mensaje?: string) => {
    confirmaciones.push(String(mensaje));
    return true;
  };
  win.alert = () => undefined;
  let blobs = 0;
  win.URL.createObjectURL = () => `blob:clasica/${++blobs}`;
  win.URL.revokeObjectURL = () => undefined;

  const ejecutar = (codigo: string) => win.eval(codigo);
  const visible = (el: Element) => !(el as HTMLElement).closest("[style*='display:none'],[style*='display: none']");

  return {
    win,
    doc,
    peticiones,
    pestanas,
    confirmaciones,
    errores,
    responder: (ruta, r) => respuestas.push({ ruta, r }),
    ejecutar,
    iniciarSesion: () =>
      ejecutar(
        'token="token-de-prueba"; empresa={id:"e1",nombre:"Empresa Demo",rolCodigo:"propietario"};' +
          ' usuario={id:"u1",nombre:"Ana"}; permisosSesion=[];',
      ),
    tituloModal: () => doc.getElementById("modalTitle")?.textContent ?? "",
    modalAbierto: () => (doc.getElementById("modalBg") as HTMLElement | null)?.style.display === "grid",
    textoToast: () => doc.getElementById("toast")?.textContent ?? "",
    boton: (texto, dentro) => {
      const todos = [...(dentro ?? doc).querySelectorAll("button")].filter(
        (b) => (b.textContent ?? "").replace(/\s+/g, " ").trim() === texto && visible(b),
      );
      if (todos.length === 0) throw new Error(`No hay ningún botón «${texto}» en la interfaz clásica.`);
      return todos[0] as HTMLButtonElement;
    },
    esperar: async () => {
      for (let i = 0; i < 5; i++) await new Promise((r) => setTimeout(r, 0));
    },
    cerrar: () => iframe.remove(),
  };
}
