// Los proveedores de un artículo: cómo se le pide a cada uno y a qué precio, por fechas y por cantidad. Se leen aparte de la
// ficha y se guardan con ella.
import { useCallback, useEffect, useState } from "react";
import { api } from "./cliente";
import { factorDe, nuevaClave, type FormularioArticulo } from "./articulos";
import { numeroDeTexto } from "./tabla";
import { mismaUnidad } from "./unidades";
import { hoyIso } from "./hoy";

export type OrigenPrecio = "Manual" | "Albaran" | "Modificacion" | "Importacion" | "Oferta";

export interface PrecioProveedor {
  desde: string;
  hasta: string | null;
  /** Desde qué cantidad vale, en la unidad en la que se pide. */
  cantidadDesde: number;
  precio: number;
  descuento: number;
  descuento2: number;
  pvpRecomendado: number | null;
  neto: number;
  vigente: boolean;
  origen: OrigenPrecio;
  documento: string | null;
  actualizadoEn: string;
}

export interface ProveedorArticulo {
  proveedorId: string;
  habitual: boolean;
  activo: boolean;
  referenciaProveedor: string | null;
  descripcionProveedor: string | null;
  unidadPedido: string;
  cantidadMinima: number;
  multiplo: number;
  plazoEntregaDias: number;
  unidadPrecio: string;
  /** Cuántas de esas unidades cuestan el precio (1, 100, 1.000…). */
  precioPor: number;
  divisa: string;
  observaciones: string | null;
  precios: PrecioProveedor[];
  /** Lo que cuesta hoy una unidad base, con descuentos y en su divisa; null si hoy no tiene precio. */
  precioCompra: number | null;
  precioCompraEuros: number | null;
  /** La última mercancía que ha servido: en unidades base y a lo que costó cada una, en euros y con descuentos. */
  ultimaCompra?: { fecha: string; cantidad: number; precio: number; documento: string | null } | null;
}

export interface FilaPrecio {
  clave: string;
  desde: string;
  hasta: string;
  cantidadDesde: string;
  precio: string;
  descuento: string;
  descuento2: string;
  pvpRecomendado: string;
  origen: OrigenPrecio;
  documento: string | null;
}

export interface FilaProveedor {
  clave: string;
  proveedorId: string;
  activo: boolean;
  referenciaProveedor: string;
  descripcionProveedor: string;
  /** Vacía: la de compra del artículo. */
  unidadPedido: string;
  cantidadMinima: string;
  multiplo: string;
  plazoEntregaDias: string;
  /** Vacía: la unidad base del artículo. */
  unidadPrecio: string;
  precioPor: string;
  divisa: string;
  observaciones: string;
  precios: FilaPrecio[];
}

export const ORIGENES_PRECIO: Record<OrigenPrecio, string> = {
  Manual: "Ficha",
  Albaran: "Albarán",
  Oferta: "Oferta",
  Modificacion: "Modificación de precios",
  Importacion: "Tarifa del proveedor",
};

const txt = (n: number | null | undefined) => (n ? String(n).replace(".", ",") : "");
const redondeo = (n: number, decimales: number) => Math.round((n + Number.EPSILON) * 10 ** decimales) / 10 ** decimales;

/** Un importe con hasta cuatro decimales en su divisa: 0,1234 € · 1,50 USD. */
export function enDivisa(n: number, divisa: string): string {
  const [entera, decimal] = Math.abs(n).toFixed(4).split(".");
  const texto = `${n < 0 ? "−" : ""}${entera.replace(/\B(?=(\d{3})+(?!\d))/g, ".")},${decimal.replace(/0{1,2}$/, "")}`;
  return `${texto}\u00a0${!divisa || divisa === "EUR" ? "€" : divisa}`;
}

export function filaDe(p: ProveedorArticulo): FilaProveedor {
  return {
    clave: nuevaClave(), proveedorId: p.proveedorId, activo: p.activo, referenciaProveedor: p.referenciaProveedor ?? "", descripcionProveedor: p.descripcionProveedor ?? "",
    unidadPedido: p.unidadPedido, cantidadMinima: txt(p.cantidadMinima), multiplo: txt(p.multiplo), plazoEntregaDias: txt(p.plazoEntregaDias), unidadPrecio: p.unidadPrecio,
    precioPor: txt(p.precioPor), divisa: p.divisa, observaciones: p.observaciones ?? "",
    precios: p.precios.map((x) => ({
      clave: nuevaClave(), desde: x.desde, hasta: x.hasta ?? "", cantidadDesde: txt(x.cantidadDesde), precio: txt(x.precio), descuento: txt(x.descuento), descuento2: txt(x.descuento2),
      pvpRecomendado: txt(x.pvpRecomendado), origen: x.origen, documento: x.documento,
    })),
  };
}

export const precioVacio = (desde: string): FilaPrecio => ({
  clave: nuevaClave(), desde, hasta: "", cantidadDesde: "", precio: "", descuento: "", descuento2: "", pvpRecomendado: "", origen: "Manual", documento: null,
});

/** Proveedor nuevo: se le pide en la unidad de compra del artículo y empieza con el precio de su ficha. */
export function filaNueva(form: FormularioArticulo): FilaProveedor {
  return {
    clave: nuevaClave(), proveedorId: "", activo: true, referenciaProveedor: "", descripcionProveedor: "", unidadPedido: "", cantidadMinima: "", multiplo: "",
    plazoEntregaDias: "", unidadPrecio: "", precioPor: "1", divisa: "EUR", observaciones: "", precios: [{ ...precioVacio(hoyIso()), precio: form.precioCompra }],
  };
}

type Unidades = Pick<FormularioArticulo, "unidad" | "unidadCompra" | "unidades">;

/** Las unidades del artículo, con la base la primera. */
export const unidadesDe = (form: Unidades) => [form.unidad || "ud", ...form.unidades.map((u) => u.unidad).filter(Boolean)];
export const unidadPedidoDe = (form: Unidades, f: FilaProveedor) => f.unidadPedido || form.unidadCompra || form.unidad || "ud";
export const unidadPrecioDe = (form: Unidades, f: FilaProveedor) => f.unidadPrecio || form.unidad || "ud";

/** Los precios de la lista que vale un día, del tramo menor al mayor: de las que valen, la que ha empezado más tarde. */
export function preciosDelDia(precios: FilaPrecio[], dia: string): FilaPrecio[] {
  const valen = precios.filter((p) => p.desde && p.desde <= dia && (!p.hasta || p.hasta >= dia));
  const desde = valen.reduce((m, p) => (p.desde > m ? p.desde : m), "");
  return valen.filter((p) => p.desde === desde).sort((a, b) => (numeroDeTexto(a.cantidadDesde) ?? 0) - (numeroDeTexto(b.cantidadDesde) ?? 0));
}

/** El precio que se aplica a una cantidad: el del mayor tramo que alcanza o, si no llega a ninguno, el del primero. */
export function precioPara(precios: FilaPrecio[], dia: string, cantidad: number): FilaPrecio | undefined {
  const tramos = preciosDelDia(precios, dia);
  return [...tramos].reverse().find((p) => (numeroDeTexto(p.cantidadDesde) ?? 0) <= cantidad) ?? tramos[0];
}

/** Lo que cuesta una unidad base del artículo con ese precio, con sus descuentos; null si no está escrito. */
export function netoPorBase(form: Unidades, f: FilaProveedor, p: FilaPrecio | undefined): number | null {
  const precio = p && numeroDeTexto(p.precio);
  const por = numeroDeTexto(f.precioPor) ?? 1;
  const unidad = unidadPrecioDe(form, f);
  if (!p || !precio || por <= 0 || !unidadesDe(form).some((u) => mismaUnidad(u, unidad))) return null;
  const queda = (d: string) => 1 - (numeroDeTexto(d) ?? 0) / 100;
  return redondeo((precio * queda(p.descuento) * queda(p.descuento2)) / por / factorDe(form, unidad), 4);
}

/** Lo mínimo que se le puede pedir, con sus múltiplos, en la unidad de pedido. */
export function minimoPedido(f: FilaProveedor): number {
  const minimo = numeroDeTexto(f.cantidadMinima) ?? 0;
  const multiplo = numeroDeTexto(f.multiplo) ?? 0;
  return multiplo > 0 ? redondeo(Math.ceil(minimo / multiplo) * multiplo, 3) : minimo;
}

/** Empieza una lista con los precios que valen hoy: se cambia lo que haga falta y los anteriores quedan en el histórico. */
export function conListaNueva(precios: FilaPrecio[], desde: string): FilaPrecio[] {
  const hoy = preciosDelDia(precios, desde);
  if (hoy[0]?.desde === desde) return precios;
  const nuevos = hoy.length > 0 ? hoy.map((p) => ({ ...p, clave: nuevaClave(), desde, origen: "Manual" as const, documento: null })) : [precioVacio(desde)];
  return [...nuevos, ...precios];
}

function numero(texto: string, campo: string, entero = false): number {
  if (!texto.trim()) return 0;
  const n = numeroDeTexto(texto);
  if (n === null || Number.isNaN(n)) throw new Error(`${campo}: «${texto}» no es un número.`);
  if (n < 0) throw new Error(`${campo} no puede ser negativo.`);
  if (entero && !Number.isInteger(n)) throw new Error(`${campo} debe ser un número entero.`);
  return n;
}

/** Lo que se envía a la API de un proveedor. Los precios sin importe se descartan. Lanza el error que lo impide. */
export function cuerpoProveedor(form: Unidades, f: FilaProveedor) {
  const sinUsar = [f.unidadPedido, f.unidadPrecio].find((u) => u && !unidadesDe(form).some((x) => mismaUnidad(x, u)));
  if (sinUsar) throw new Error(`El artículo no tiene la unidad «${sinUsar}»: selecciona otra en las condiciones del proveedor.`);
  const precios = f.precios.filter((p) => p.precio.trim()).map((p) => {
    if (!p.desde) throw new Error("Indica la fecha de inicio de cada precio.");
    if (p.hasta && p.hasta < p.desde) throw new Error("Un precio no puede terminar antes de empezar.");
    return {
      desde: p.desde, hasta: p.hasta || null, cantidadDesde: numero(p.cantidadDesde, "La cantidad de un tramo"), precio: numero(p.precio, "El precio"), descuento: numero(p.descuento, "El descuento"),
      descuento2: numero(p.descuento2, "El segundo descuento"), pvpRecomendado: p.pvpRecomendado.trim() ? numero(p.pvpRecomendado, "El PVP recomendado") : null,
    };
  });
  return {
    proveedorId: f.proveedorId, activo: f.activo, referenciaProveedor: f.referenciaProveedor.trim() || null, descripcionProveedor: f.descripcionProveedor.trim() || null,
    unidadPedido: f.unidadPedido || null, cantidadMinima: numero(f.cantidadMinima, "El mínimo de pedido"), multiplo: numero(f.multiplo, "El múltiplo de pedido"),
    plazoEntregaDias: numero(f.plazoEntregaDias, "El plazo", true), unidadPrecio: f.unidadPrecio || null, precioPor: f.precioPor.trim() ? numero(f.precioPor, "La cantidad del precio") : 1,
    divisa: f.divisa || "EUR", observaciones: f.observaciones.trim() || null, precios,
  };
}

interface Opciones {
  /** El artículo; sin él, un alta. */
  id?: string;
  /** Alta copiando otro artículo: toma sus proveedores, menos la referencia, que identifica a cada artículo. */
  copiaDe?: string;
}

/** Los proveedores en la ficha de un artículo: se leen al abrirla y se guardan con ella si han cambiado. */
export function useProveedoresArticulo({ id, copiaDe }: Opciones) {
  const deQuien = id ?? copiaDe;
  const [filas, setFilas] = useState<FilaProveedor[] | null>(deQuien ? null : []);
  const [leidas, setLeidas] = useState<ProveedorArticulo[]>([]);
  const [cambiadas, setCambiadas] = useState(false);
  const [error, setError] = useState("");

  const cargar = useCallback(() => {
    if (!deQuien) return;
    let vigente = true;
    api.get<ProveedorArticulo[]>(`/productos/${deQuien}/proveedores`)
      .then((l) => {
        if (!vigente) return;
        const lista = Array.isArray(l) ? l : [];
        setLeidas(id ? lista : []);
        setFilas(lista.map((p) => (id ? filaDe(p) : { ...filaDe(p), referenciaProveedor: "" })));
        setCambiadas(!id && lista.length > 0);
      })
      .catch((e: Error) => vigente && setError(e.message || "No se pudieron leer los proveedores."));
    return () => {
      vigente = false;
    };
    // Tras el alta, el artículo ya tiene id pero lo escrito aún no se ha guardado: no se vuelve a leer.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  useEffect(cargar, [cargar]);

  return {
    filas: filas ?? [],
    cargando: filas === null && !error,
    error,
    /** Como está guardado un proveedor, para enseñar su precio en euros mientras no se cambie. */
    leida: (proveedorId: string) => leidas.find((p) => p.proveedorId === proveedorId),
    poner: (fila: FilaProveedor) => {
      setFilas((l) => (l?.some((f) => f.clave === fila.clave) ? l.map((f) => (f.clave === fila.clave ? fila : f)) : [...(l ?? []), fila]));
      setCambiadas(true);
    },
    quitar: (clave: string) => {
      setFilas((l) => (l ?? []).filter((f) => f.clave !== clave));
      setCambiadas(true);
    },
    /** Lo que impide guardar, o null. */
    revisar(form: FormularioArticulo): string | null {
      if (!deQuien || id) {
        if (!cambiadas) return null;
      } else if (filas === null && !error) {
        return "Los proveedores del artículo de origen se están cargando. Guarda de nuevo en unos segundos.";
      }
      try {
        (filas ?? []).forEach((f) => cuerpoProveedor(form, f));
        return null;
      } catch (e) {
        return (e as Error).message;
      }
    },
    async guardar(articuloId: string, form: FormularioArticulo) {
      if (!cambiadas || filas === null) return;
      const lista = await api.put<ProveedorArticulo[]>(`/productos/${articuloId}/proveedores`, { proveedores: filas.map((f) => cuerpoProveedor(form, f)) });
      if (Array.isArray(lista)) {
        setLeidas(lista);
        setFilas(lista.map(filaDe));
      }
      setCambiadas(false);
    },
  };
}
export type EstadoProveedores = ReturnType<typeof useProveedoresArticulo>;
