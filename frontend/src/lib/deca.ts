// A7c4: documento electrónico de control administrativo (DeCA) del transporte público de mercancías por carretera
// (Orden FOM/2861/2012 y Resolución de 5 de junio de 2026): el PDF con su código QR que acompaña al vehículo.

/** Por qué un transporte por carretera no lo necesita. */
export type ExencionDeca = "Ninguna" | "Internacional" | "Paqueteria" | "SinAutorizacion" | "Mudanza" | "VehiculosAveriados";
export type EstadoDeca = "NoNecesita" | "Pendiente" | "Emitido";

export const EXENCIONES: { valor: ExencionDeca; nombre: string }[] = [
  { valor: "Ninguna", nombre: "Lo necesita" },
  { valor: "Internacional", nombre: "No: sale de España o entra, lleva la carta internacional (CMR)" },
  { valor: "Paqueteria", nombre: "No: paquetería, pocos bultos que maneja una persona sola" },
  { valor: "SinAutorizacion", nombre: "No: el vehículo no necesita autorización de transporte" },
  { valor: "Mudanza", nombre: "No: mudanza" },
  { valor: "VehiculosAveriados", nombre: "No: vehículos averiados o accidentados" },
];

export interface CambioDeca {
  version: number;
  momento: string;
  motivo: string;
  dato: string;
  antes: string | null;
  ahora: string | null;
}

export interface Deca {
  /** La dirección del código QR: descarga el PDF sin identificarse. */
  url: string;
  emitidoEn: string;
  modificadoEn: string | null;
  version: number;
  /** Último día en que se puede descargar con su dirección. */
  descargaHasta: string;
  cambios: CambioDeca[];
}

export interface VersionDeca {
  version: number;
  momento: string;
  /** Vacío en la primera. */
  motivo: string;
  cambios: CambioDeca[];
}

/** Lo emitido y cada modificación, de la última a la primera. */
export function versionesDeca(d: Deca): VersionDeca[] {
  const versiones: VersionDeca[] = [{ version: 1, momento: d.emitidoEn, motivo: "", cambios: [] }];
  for (const c of [...d.cambios].sort((a, b) => a.version - b.version)) {
    let v = versiones.find((x) => x.version === c.version);
    if (!v) versiones.push((v = { version: c.version, momento: c.momento, motivo: c.motivo, cambios: [] }));
    v.cambios.push(c);
  }
  return versiones.reverse();
}

/** WhatsApp con el mensaje escrito: al móvil del conductor o, sin él, a quien se elija. Sin prefijo, el móvil es español. */
export function enlaceWhatsApp(telefono: string, texto: string): string {
  const escrito = telefono.trim();
  const cifras = escrito.replace(/\D/g, "").replace(/^00/, "");
  const numero = escrito.startsWith("+") || escrito.startsWith("00") ? cifras : /^[67]\d{8}$/.test(cifras) ? `34${cifras}` : "";
  return `https://wa.me/${numero}?text=${encodeURIComponent(texto)}`;
}

/** Guarda en el equipo un fichero ya descargado. */
export function guardarFichero(contenido: Blob, nombre: string) {
  const url = URL.createObjectURL(contenido);
  const a = document.createElement("a");
  a.href = url;
  a.download = nombre;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
