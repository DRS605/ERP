import { ErrorArticulo, nuevaClave, numero, type FormularioArticulo } from "./articulos";
import { numeroDeTexto } from "./tabla";

/** Se fabrica o se confecciona (tiene sus propias existencias) o es un kit: se vende como uno y salen las de sus componentes. */
export type TipoComposicion = "Fabricacion" | "Kit";

export const TIPOS_COMPOSICION: { valor: TipoComposicion; nombre: string }[] = [
  { valor: "Kit", nombre: "Kit: se vende por sus componentes" },
  { valor: "Fabricacion", nombre: "Se fabrica o se confecciona" },
];

export interface Componente {
  componenteId: string;
  nombre: string;
  cantidad: number;
  unidad: string;
  costeUnitario: number;
  costeLinea: number;
  referencia?: string | null;
  merma?: number;
  ajustePrecio?: number;
  precioUnitario?: number;
  activo?: boolean;
  /** Si es a su vez un compuesto, de qué tipo. */
  composicion?: TipoComposicion | null;
  /** Lo que hay en la empresa; de un kit, los que se pueden montar. Null = no lleva existencias. */
  stock?: number | null;
  componentes?: Componente[] | null;
}

/** Lo que hace falta de un material para una unidad, bajando hasta lo que no se compone de nada. */
export interface Material {
  productoId: string;
  referencia: string | null;
  nombre: string;
  unidad: string;
  cantidad: number;
  stock: number | null;
}

export interface CompuestoIgual {
  id: string;
  referencia: string | null;
  nombre: string;
}

export interface Composicion {
  productoId: string;
  esCompuesto: boolean;
  costeTotal: number;
  componentes: Componente[];
  tipo?: TipoComposicion | null;
  precioSegunComponentes?: boolean;
  ajustePrecio?: number;
  costeSegunComponentes?: boolean;
  desglosarEnDocumentos?: boolean;
  niveles?: number;
  disponible?: number | null;
  materiales?: Material[] | null;
}

/** Un compuesto que lleva este artículo: directamente (nivel 1) o dentro de otro. */
export interface UsoComponente {
  productoId: string;
  referencia: string | null;
  nombre: string;
  activo: boolean;
  tipo: TipoComposicion;
  nivel: number;
  cantidad: number;
}

/** Fila editable de la composición. */
export interface FilaComponente {
  clave: string;
  componenteId: string;
  cantidad: string;
  merma: string;
  ajuste: string;
}

/** Cómo se comporta el compuesto. */
export interface ReglasComposicion {
  tipo: TipoComposicion;
  precioSegun: boolean;
  /** Lo que sube o baja el precio del conjunto, en %. */
  ajuste: string;
  costeSegun: boolean;
  desglosar: boolean;
}

const texto = (n: number | null | undefined) => (n ? String(n).replace(".", ",") : "");

export const filaComponente = (): FilaComponente => ({ clave: nuevaClave(), componenteId: "", cantidad: "1", merma: "", ajuste: "" });

/** Lo que va en el formulario de la composición leída. */
export function formularioComposicion(c: Composicion | null): Pick<FormularioArticulo, "componentes" | "reglas"> {
  return {
    componentes: (c?.componentes ?? []).map((x) => ({ clave: nuevaClave(), componenteId: x.componenteId, cantidad: texto(x.cantidad), merma: texto(x.merma), ajuste: texto(x.ajustePrecio) })),
    reglas: {
      tipo: c?.tipo ?? "Fabricacion", precioSegun: !!c?.precioSegunComponentes, ajuste: texto(c?.ajustePrecio), costeSegun: !!c?.costeSegunComponentes, desglosar: !!c?.desglosarEnDocumentos,
    },
  };
}

type ConComposicion = Pick<FormularioArticulo, "componentes" | "reglas">;

export const esCompuesto = (f: ConComposicion) => f.componentes.some((c) => c.componenteId);
/** Es un kit: no tiene existencias propias y cuesta lo que sus componentes. */
export const esKit = (f: ConComposicion) => esCompuesto(f) && f.reglas.tipo === "Kit";
/** Su precio de venta sale de los de sus componentes. */
export const precioCalculado = (f: ConComposicion) => esCompuesto(f) && f.reglas.precioSegun;
/** Su precio de compra sale de los de sus componentes: en un kit, siempre. */
export const costeCalculado = (f: ConComposicion) => esCompuesto(f) && (f.reglas.tipo === "Kit" || f.reglas.costeSegun);

const lee = (t: string, campo: string, negativo = false) => numero(t, campo, "composicion", { negativo }) ?? 0;

/** Composición (PUT /productos/{id}/composicion). Las filas sin componente se descartan; vacía, la quita. */
export function cuerpoComposicion(f: ConComposicion) {
  const filas = f.componentes.filter((c) => c.componenteId);
  if (filas.length === 0) return { componentes: [] };
  if (new Set(filas.map((c) => c.componenteId)).size !== filas.length) {
    throw new ErrorArticulo("Un componente aparece dos veces en la composición: suma las cantidades en una sola línea.", "composicion");
  }
  const kit = f.reglas.tipo === "Kit";
  return {
    componentes: filas.map((c) => {
      const cantidad = lee(c.cantidad, "Cantidad del componente");
      if (cantidad <= 0) throw new ErrorArticulo("La cantidad de cada componente tiene que ser mayor que cero.", "composicion");
      return { componenteId: c.componenteId, cantidad, merma: kit ? 0 : lee(c.merma, "Merma"), ajustePrecio: f.reglas.precioSegun ? lee(c.ajuste, "Ajuste del precio", true) : 0 };
    }),
    tipo: f.reglas.tipo,
    precioSegunComponentes: f.reglas.precioSegun,
    ajustePrecio: f.reglas.precioSegun ? lee(f.reglas.ajuste, "Ajuste del conjunto", true) : 0,
    costeSegunComponentes: kit || f.reglas.costeSegun,
    desglosarEnDocumentos: kit && f.reglas.desglosar,
  };
}

/** ¿Ha cambiado la composición respecto a la leída? (en un alta no hay ninguna leída). */
export const cambiaComposicion = (leida: Composicion | null, f: ConComposicion): boolean =>
  JSON.stringify(cuerpoComposicion(formularioComposicion(leida))) !== JSON.stringify(cuerpoComposicion(f));

/** Lo que se necesita de cada componente para calcular el compuesto. */
export interface DatosComponente {
  precioUnitario: number;
  precioCompra: number;
  pesoNeto?: number | null;
  pesoBruto?: number | null;
  esServicio?: boolean;
}

const redondear = (n: number, decimales = 4) => Math.round((n + Number.EPSILON) * 10 ** decimales) / 10 ** decimales;

/** Lo que aporta una fila: su cantidad con la merma, lo que cuesta y lo que vale con su ajuste. */
export function importeComponente(fila: FilaComponente, datos: DatosComponente | undefined, reglas: ReglasComposicion) {
  const cantidad = numeroDeTexto(fila.cantidad) ?? 0;
  const merma = reglas.tipo === "Kit" ? 0 : (numeroDeTexto(fila.merma) ?? 0);
  const ajuste = reglas.precioSegun ? (numeroDeTexto(fila.ajuste) ?? 0) : 0;
  return { cantidad, coste: (datos?.precioCompra ?? 0) * cantidad * (1 + merma / 100), venta: (datos?.precioUnitario ?? 0) * cantidad * (1 + ajuste / 100) };
}

/** Cifras del compuesto: lo que cuesta, lo que valen sus componentes, el precio que sale con el ajuste y lo que pesa. */
export function cifrasComposicion(f: ConComposicion, datosDe: (id: string) => DatosComponente | undefined) {
  let coste = 0, venta = 0, neto = 0, bruto = 0, faltaPeso = false;
  for (const fila of f.componentes) {
    const datos = datosDe(fila.componenteId);
    if (!datos) continue;
    const importe = importeComponente(fila, datos, f.reglas);
    coste += importe.coste;
    venta += importe.venta;
    if (datos.esServicio) continue;
    const pesaNeto = datos.pesoNeto ?? datos.pesoBruto;
    if (pesaNeto == null) faltaPeso = true;
    else {
      neto += pesaNeto * importe.cantidad;
      bruto += (datos.pesoBruto ?? pesaNeto) * importe.cantidad;
    }
  }
  const ajuste = f.reglas.precioSegun ? (numeroDeTexto(f.reglas.ajuste) ?? 0) : 0;
  return {
    coste: redondear(coste), venta: redondear(venta), precio: redondear(venta * (1 + ajuste / 100)),
    peso: !faltaPeso && neto > 0 ? { neto: redondear(neto, 3), bruto: redondear(bruto, 3) } : null, faltaPeso,
  };
}

/** Cambia una fila de sitio. */
export function moverFila<T>(filas: T[], de: number, a: number): T[] {
  const nuevas = [...filas];
  nuevas.splice(a, 0, ...nuevas.splice(de, 1));
  return nuevas;
}
