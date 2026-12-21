import { numeroDeTexto } from "./tabla";

// Artículos del catálogo (compartidos por el grupo): tipos de la API, el formulario de la ficha y los cálculos que
// enseña (margen, PVP con IVA). Lo usan la lista de artículos y la ficha, en la interfaz React y en el marco de la clásica.

export type TipoArticulo = "Bien" | "Servicio";
export type ClaseArticulo = "Mercaderia" | "ProductoTerminado" | "Semielaborado" | "MateriaPrima" | "Envase" | "Servicio" | "Otros";
export type SeguimientoArticulo = "Ninguno" | "Lote" | "Serie";

export const CLASES_ARTICULO: { valor: ClaseArticulo; nombre: string; ayuda: string }[] = [
  { valor: "Mercaderia", nombre: "Mercadería", ayuda: "Se compra y se vende sin transformar." },
  { valor: "ProductoTerminado", nombre: "Producto terminado", ayuda: "Lo fabrica o confecciona la empresa para venderlo." },
  { valor: "Semielaborado", nombre: "Semielaborado", ayuda: "Producto a medio fabricar, que entra en otro." },
  { valor: "MateriaPrima", nombre: "Materia prima", ayuda: "Se consume en la producción o en el campo (abonos, semillas…)." },
  { valor: "Envase", nombre: "Envase o embalaje", ayuda: "Cajas, palés, envases retornables…" },
  { valor: "Servicio", nombre: "Servicio", ayuda: "Prestación de servicios: no tiene stock ni lleva recargo de equivalencia." },
  { valor: "Otros", nombre: "Otros", ayuda: "Cualquier otro bien." },
];

export const SEGUIMIENTOS: { valor: SeguimientoArticulo; nombre: string }[] = [
  { valor: "Ninguno", nombre: "Sin lote ni serie" },
  { valor: "Lote", nombre: "Por lote" },
  { valor: "Serie", nombre: "Por número de serie" },
];

export const nombreClase = (c: ClaseArticulo) => CLASES_ARTICULO.find((x) => x.valor === c)?.nombre ?? c;

/** La naturaleza fiscal de una clase: solo el servicio es prestación de servicios. */
export const tipoDeClase = (c: ClaseArticulo): TipoArticulo => (c === "Servicio" ? "Servicio" : "Bien");

export interface ProveedorArticulo {
  proveedorId: string;
  precioCompra: number;
  plazoEntregaDias: number;
  referenciaProveedor: string | null;
  preferente: boolean;
  cantidadMinima: number;
}

export interface Articulo {
  id: string;
  referencia: string;
  nombre: string;
  tipo: TipoArticulo;
  clase: ClaseArticulo;
  precioUnitario: number;
  precioCompra: number;
  codigoIva: string;
  porcentajeIva: number;
  unidad: string;
  activo: boolean;
  proveedorHabitualId: string | null;
  controlarStock: boolean;
  stock: number;
  unidadCompra: string | null;
  factorCompra: number;
  unidadVenta: string | null;
  factorVenta: number;
  seguimiento: SeguimientoArticulo;
  esCompuesto: boolean;
  productoPadreId: string | null;
  esPlantilla: boolean;
  variante: string;
  familia: string | null;
  familiaId: string | null;
  actividadNegocioId: string | null;
  stockMinimo: number;
  stockMaximo: number;
  pesoNeto: number | null;
  pesoBruto: number | null;
  alto: number | null;
  ancho: number | null;
  fondo: number | null;
  paisOrigen: string | null;
  codigoIntrastat: string | null;
  codigoBarras: string | null;
  marca: string | null;
  fabricante: string | null;
  plazoEntregaDias: number;
  stockSeguridad: number;
  proveedores: ProveedorArticulo[] | null;
  descripcionCorta: string | null;
  descripcion: string | null;
  alias: string | null;
  observaciones: string | null;
  seVende: boolean;
  seCompra: boolean;
  tieneImagen: boolean;
  creadoEn?: string | null;
  actualizadoEn?: string | null;
}

export interface PaginaArticulos {
  elementos: Articulo[];
  total: number;
  pagina: number;
  tamanoPagina: number;
}

export interface FamiliaArticulo {
  id: string;
  nombre: string;
  rutaCompleta: string;
  codigoIvaDefecto: string | null;
  activo?: boolean;
}

export interface ImpuestoArticulo {
  codigo: string;
  nombre: string;
  porcentaje: number;
}

export interface HistoricoPrecio {
  registradoEn: string;
  precioVenta: number;
  precioCompra: number;
}

export interface MovimientoStock {
  fecha: string;
  tipo: string;
  cantidad: number;
  stockResultante: number;
  motivo: string | null;
}

export interface Componente {
  componenteId: string;
  nombre: string;
  cantidad: number;
  unidad: string;
  costeUnitario: number;
  costeLinea: number;
}

export interface Composicion {
  productoId: string;
  esCompuesto: boolean;
  costeTotal: number;
  componentes: Componente[];
}

/** Fila editable de proveedor del artículo. */
export interface FilaProveedor {
  clave: string;
  proveedorId: string;
  precioCompra: string;
  plazoEntregaDias: string;
  referenciaProveedor: string;
  cantidadMinima: string;
  preferente: boolean;
}

/** Fila editable de la composición (escandallo). */
export interface FilaComponente {
  clave: string;
  componenteId: string;
  cantidad: string;
}

export interface FormularioArticulo {
  referencia: string;
  nombre: string;
  clase: ClaseArticulo;
  familiaId: string;
  descripcionCorta: string;
  descripcion: string;
  alias: string;
  observaciones: string;
  seVende: boolean;
  seCompra: boolean;
  precioUnitario: string;
  precioCompra: string;
  codigoIva: string;
  unidad: string;
  unidadCompra: string;
  factorCompra: string;
  unidadVenta: string;
  factorVenta: string;
  pesoNeto: string;
  pesoBruto: string;
  alto: string;
  ancho: string;
  fondo: string;
  paisOrigen: string;
  codigoIntrastat: string;
  codigoBarras: string;
  marca: string;
  fabricante: string;
  controlarStock: boolean;
  seguimiento: SeguimientoArticulo;
  stockInicial: string;
  stockMinimo: string;
  stockMaximo: string;
  stockSeguridad: string;
  plazoEntregaDias: string;
  proveedorHabitualId: string;
  proveedores: FilaProveedor[];
  actividadNegocioId: string;
  componentes: FilaComponente[];
}

let claves = 0;
export const nuevaClave = () => `f${++claves}`;

/** Número para un campo de texto: vacío si no hay, con coma decimal. */
const txt = (n: number | null | undefined) => (n === null || n === undefined ? "" : String(n).replace(".", ","));
const txtSinCero = (n: number | null | undefined) => (n ? txt(n) : "");

export function formularioVacio(): FormularioArticulo {
  return {
    referencia: "", nombre: "", clase: "Mercaderia", familiaId: "", descripcionCorta: "", descripcion: "", alias: "", observaciones: "",
    seVende: true, seCompra: true, precioUnitario: "", precioCompra: "", codigoIva: "", unidad: "ud", unidadCompra: "", factorCompra: "1",
    unidadVenta: "", factorVenta: "1", pesoNeto: "", pesoBruto: "", alto: "", ancho: "", fondo: "", paisOrigen: "", codigoIntrastat: "",
    codigoBarras: "", marca: "", fabricante: "", controlarStock: false, seguimiento: "Ninguno", stockInicial: "", stockMinimo: "", stockMaximo: "",
    stockSeguridad: "", plazoEntregaDias: "", proveedorHabitualId: "", proveedores: [], actividadNegocioId: "", componentes: [],
  };
}

export function formularioDe(a: Articulo): FormularioArticulo {
  return {
    referencia: a.referencia ?? "", nombre: a.nombre, clase: a.clase, familiaId: a.familiaId ?? "", descripcionCorta: a.descripcionCorta ?? "",
    descripcion: a.descripcion ?? "", alias: a.alias ?? "", observaciones: a.observaciones ?? "", seVende: a.seVende, seCompra: a.seCompra,
    precioUnitario: txt(a.precioUnitario), precioCompra: txtSinCero(a.precioCompra), codigoIva: a.codigoIva ?? "", unidad: a.unidad ?? "ud",
    unidadCompra: a.unidadCompra ?? "", factorCompra: txt(a.factorCompra ?? 1), unidadVenta: a.unidadVenta ?? "", factorVenta: txt(a.factorVenta ?? 1),
    pesoNeto: txt(a.pesoNeto), pesoBruto: txt(a.pesoBruto), alto: txt(a.alto), ancho: txt(a.ancho), fondo: txt(a.fondo),
    paisOrigen: a.paisOrigen ?? "", codigoIntrastat: a.codigoIntrastat ?? "", codigoBarras: a.codigoBarras ?? "", marca: a.marca ?? "",
    fabricante: a.fabricante ?? "", controlarStock: a.controlarStock, seguimiento: a.seguimiento ?? "Ninguno", stockInicial: "",
    stockMinimo: txtSinCero(a.stockMinimo), stockMaximo: txtSinCero(a.stockMaximo), stockSeguridad: txtSinCero(a.stockSeguridad),
    plazoEntregaDias: a.plazoEntregaDias ? String(a.plazoEntregaDias) : "", proveedorHabitualId: a.proveedorHabitualId ?? "",
    proveedores: (a.proveedores ?? []).map((p) => ({
      clave: nuevaClave(), proveedorId: p.proveedorId, precioCompra: txt(p.precioCompra), plazoEntregaDias: p.plazoEntregaDias ? String(p.plazoEntregaDias) : "",
      referenciaProveedor: p.referenciaProveedor ?? "", cantidadMinima: txtSinCero(p.cantidadMinima), preferente: p.preferente,
    })),
    actividadNegocioId: a.actividadNegocioId ?? "",
    // La composición se lee aparte (GET /productos/{id}/composicion) y se añade con filasComposicion.
    componentes: [],
  };
}

/** Formulario de un artículo nuevo copiado de otro: todo menos lo que lo identifica (código y código de barras). */
export function formularioCopia(a: Articulo): FormularioArticulo {
  return { ...formularioDe(a), referencia: "", codigoBarras: "", nombre: `${a.nombre} (copia)`.slice(0, 200) };
}

export const filasComposicion = (c: Composicion | null): FilaComponente[] =>
  (c?.componentes ?? []).map((x) => ({ clave: nuevaClave(), componenteId: x.componenteId, cantidad: txt(x.cantidad) }));

/** Error del formulario que indica la pestaña del campo a corregir. */
export class ErrorArticulo extends Error {
  constructor(message: string, public readonly pestana: string) {
    super(message);
    this.name = "ErrorArticulo";
  }
}

/** Lee un número del formulario: vacío → null; mal escrito → error en su pestaña. */
function numero(texto: string, campo: string, pestana: string, opciones: { entero?: boolean; negativo?: boolean } = {}): number | null {
  if (!texto.trim()) return null;
  const n = numeroDeTexto(texto);
  if (n === null || (opciones.entero && !Number.isInteger(n)) || (!opciones.negativo && n < 0)) {
    throw new ErrorArticulo(`${campo}: escribe un número${opciones.entero ? " entero" : ""} válido.`, pestana);
  }
  return n;
}

/** Cuerpo de alta o modificación de la ficha (lo que va a POST/PUT /productos). */
export function cuerpoArticulo(f: FormularioArticulo) {
  if (!f.nombre.trim()) throw new ErrorArticulo("El nombre del artículo es obligatorio.", "datos");
  const precio = numero(f.precioUnitario, "Precio de venta", "precios");
  const factorCompra = numero(f.factorCompra, "Factor de la unidad de compra", "unidades") ?? 1;
  const factorVenta = numero(f.factorVenta, "Factor de la unidad de venta", "unidades") ?? 1;
  if (factorCompra <= 0 || factorVenta <= 0) throw new ErrorArticulo("Los factores de las unidades tienen que ser mayores que cero.", "unidades");
  return {
    referencia: f.referencia.trim() || null,
    nombre: f.nombre.trim(),
    clase: f.clase,
    tipo: tipoDeClase(f.clase),
    familiaId: f.familiaId || null,
    descripcionCorta: f.descripcionCorta.trim() || null,
    descripcion: f.descripcion.trim() || null,
    alias: f.alias.trim() || null,
    observaciones: f.observaciones.trim() || null,
    seVende: f.seVende,
    seCompra: f.seCompra,
    precioUnitario: precio ?? 0,
    precioCompra: numero(f.precioCompra, "Precio de compra", "precios") ?? 0,
    codigoIva: f.codigoIva || null,
    unidad: f.unidad.trim() || null,
    unidadCompra: f.unidadCompra.trim() || null,
    factorCompra,
    unidadVenta: f.unidadVenta.trim() || null,
    factorVenta,
    pesoNeto: numero(f.pesoNeto, "Peso neto", "unidades"),
    pesoBruto: numero(f.pesoBruto, "Peso bruto", "unidades"),
    alto: numero(f.alto, "Alto", "unidades"),
    ancho: numero(f.ancho, "Ancho", "unidades"),
    fondo: numero(f.fondo, "Fondo", "unidades"),
    paisOrigen: f.paisOrigen.trim().toUpperCase() || null,
    codigoIntrastat: f.codigoIntrastat.trim() || null,
    codigoBarras: f.codigoBarras.trim() || null,
    marca: f.marca.trim() || null,
    fabricante: f.fabricante.trim() || null,
    controlarStock: f.clase === "Servicio" ? false : f.controlarStock,
    seguimiento: f.clase === "Servicio" ? "Ninguno" : f.seguimiento,
    proveedorHabitualId: f.proveedorHabitualId || null,
    actividadNegocioId: f.actividadNegocioId || null,
    stockInicial: numero(f.stockInicial, "Stock inicial", "almacen", { negativo: false }) ?? 0,
  };
}

/** Niveles de reposición (PUT /productos/{id}/niveles-stock). */
export function cuerpoNiveles(f: FormularioArticulo) {
  const minimo = numero(f.stockMinimo, "Stock mínimo", "almacen") ?? 0;
  const maximo = numero(f.stockMaximo, "Stock máximo", "almacen") ?? 0;
  if (maximo > 0 && maximo < minimo) throw new ErrorArticulo("El stock máximo no puede ser menor que el mínimo.", "almacen");
  return {
    minimo,
    maximo,
    stockSeguridad: numero(f.stockSeguridad, "Stock de seguridad", "almacen") ?? 0,
    plazoEntregaDias: numero(f.plazoEntregaDias, "Plazo de entrega", "almacen", { entero: true }) ?? 0,
  };
}

/** Proveedores del artículo (PUT /productos/{id}/proveedores). Las filas sin proveedor se descartan. */
export function cuerpoProveedores(f: FormularioArticulo) {
  const filas = f.proveedores.filter((p) => p.proveedorId);
  const ids = new Set<string>();
  for (const p of filas) {
    if (ids.has(p.proveedorId)) throw new ErrorArticulo("Un proveedor aparece dos veces en la lista de proveedores.", "proveedores");
    ids.add(p.proveedorId);
  }
  return {
    proveedores: filas.map((p) => ({
      proveedorId: p.proveedorId,
      precioCompra: numero(p.precioCompra, "Precio del proveedor", "proveedores") ?? 0,
      plazoEntregaDias: numero(p.plazoEntregaDias, "Plazo del proveedor", "proveedores", { entero: true }) ?? 0,
      referenciaProveedor: p.referenciaProveedor.trim() || null,
      preferente: p.preferente,
      cantidadMinima: numero(p.cantidadMinima, "Cantidad mínima", "proveedores") ?? 0,
    })),
  };
}

/** Composición (PUT /productos/{id}/composicion). Las filas sin componente se descartan; vacía, la quita. */
export function cuerpoComposicion(f: FormularioArticulo) {
  const filas = f.componentes.filter((c) => c.componenteId);
  if (new Set(filas.map((c) => c.componenteId)).size !== filas.length) {
    throw new ErrorArticulo("Un componente aparece dos veces en la composición: suma las cantidades en una sola línea.", "composicion");
  }
  return {
    componentes: filas.map((c) => {
      const cantidad = numero(c.cantidad, "Cantidad del componente", "composicion") ?? 0;
      if (cantidad <= 0) throw new ErrorArticulo("La cantidad de cada componente tiene que ser mayor que cero.", "composicion");
      return { componenteId: c.componenteId, cantidad };
    }),
  };
}

/** ¿Ha cambiado la composición respecto a la leída? (en un alta no hay ninguna leída). */
export function cambiaComposicion(leida: Composicion | null, f: FormularioArticulo): boolean {
  const firma = (l: { componenteId: string; cantidad: number }[]) => l.map((c) => `${c.componenteId}:${c.cantidad}`).sort().join("|");
  return firma(leida?.componentes ?? []) !== firma(cuerpoComposicion(f).componentes);
}

/** ¿Han cambiado los niveles o los proveedores respecto a la ficha leída? (para no llamar a la API sin necesidad). */
export function cambianNiveles(a: Articulo, f: FormularioArticulo): boolean {
  const n = cuerpoNiveles(f);
  return n.minimo !== a.stockMinimo || n.maximo !== a.stockMaximo || n.stockSeguridad !== a.stockSeguridad || n.plazoEntregaDias !== a.plazoEntregaDias;
}

export function cambianProveedores(a: Articulo, f: FormularioArticulo): boolean {
  const antes = (a.proveedores ?? []).map((p) => ({ ...p, referenciaProveedor: p.referenciaProveedor ?? null }));
  return JSON.stringify(antes) !== JSON.stringify(cuerpoProveedores(f).proveedores);
}

/** Margen sobre el precio de venta, en %: (venta − coste) / venta. Null si no hay venta. */
export function margen(venta: number | null, coste: number | null): number | null {
  if (!venta || venta <= 0 || coste === null) return null;
  return Math.round(((venta - coste) / venta) * 10000) / 100;
}

/** Precio de venta con IVA (PVP) a partir del precio sin IVA y el porcentaje. */
export function conIva(venta: number | null, porcentaje: number): number | null {
  if (venta === null) return null;
  return Math.round(venta * (1 + porcentaje / 100) * 10000) / 10000;
}

/** Precio sin IVA a partir del PVP (para quien piensa en precio de estantería). */
export function sinIva(pvp: number, porcentaje: number): number {
  return Math.round((pvp / (1 + porcentaje / 100)) * 10000) / 10000;
}

/** Pestaña en la que está el error que devuelve la API, por su texto. */
export function pestanaArticulo(mensaje: string): string {
  const m = mensaje.toLowerCase();
  if (/componente|composición/.test(m)) return "composicion";
  if (/código|nombre|descripción|alias|clase|familia/.test(m)) return "datos";
  if (/precio|iva/.test(m)) return "precios";
  if (/unidad|factor|peso|país|intrastat|barras/.test(m)) return "unidades";
  if (/stock|lote|serie/.test(m)) return "almacen";
  if (/proveedor/.test(m)) return "proveedores";
  if (/observaciones/.test(m)) return "notas";
  return "datos";
}

/** Lee un fichero de imagen como Base64 con su prefijo data:. */
export function leerImagen(fichero: File): Promise<string> {
  return new Promise((resolver, rechazar) => {
    const lector = new FileReader();
    lector.onload = () => resolver(String(lector.result));
    lector.onerror = () => rechazar(new Error("No se pudo leer la imagen."));
    lector.readAsDataURL(fichero);
  });
}
