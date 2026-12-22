// Cuánto debe haber de un artículo en un almacén o en toda la empresa, todo el año o en una temporada, y cómo se repone: comprándolo o
// trayéndolo de otro almacén. Sin ninguno valen los de la ficha para toda la empresa. Son de la empresa activa.
import { useEffect, useRef, useState } from "react";
import { nuevaClave } from "./articulos";
import { api } from "./cliente";
import type { Almacen } from "./movimientosStock";
import { sesion } from "./sesion";
import { numeroDeTexto } from "./tabla";
import { cantidadCon } from "./unidades";

export interface NivelStock {
  id: string;
  /** Null = toda la empresa. */
  almacenId: string | null;
  desdeMes: number | null;
  hastaMes: number | null;
  minimo: number;
  maximo: number;
  stockSeguridad: number;
  /** Null = se calcula con el consumo. */
  puntoPedido: number | null;
  plazoEntregaDias: number | null;
  multiplo: number;
  reponer: "Compra" | "Traspaso";
  almacenOrigenId: string | null;
  proveedorId: string | null;
}

/** Un nivel como se escribe. */
export interface FilaNivel {
  clave: string;
  almacenId: string;
  /** Vacíos = todo el año. */
  desdeMes: string;
  hastaMes: string;
  minimo: string;
  maximo: string;
  stockSeguridad: string;
  puntoPedido: string;
  plazoEntregaDias: string;
  multiplo: string;
  reponer: "Compra" | "Traspaso";
  almacenOrigenId: string;
  proveedorId: string;
}

export const MESES = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

export const temporada = (f: Pick<FilaNivel, "desdeMes" | "hastaMes">) => {
  if (!f.desdeMes) return "Todo el año";
  const desde = MESES[Number(f.desdeMes) - 1], hasta = MESES[Number(f.hastaMes) - 1];
  return desde === hasta ? `En ${desde}` : `De ${desde} a ${hasta}`;
};

export const nivelVacio = (almacenId = ""): FilaNivel => ({
  clave: nuevaClave(), almacenId, desdeMes: "", hastaMes: "", minimo: "", maximo: "", stockSeguridad: "", puntoPedido: "", plazoEntregaDias: "", multiplo: "", reponer: "Compra", almacenOrigenId: "", proveedorId: "",
});

const texto = (n: number | null) => (n === null ? "" : String(n).replace(".", ","));
const sinCero = (n: number) => (n ? texto(n) : "");

export const filasNiveles = (niveles: NivelStock[]): FilaNivel[] =>
  niveles.map((n) => ({
    clave: nuevaClave(), almacenId: n.almacenId ?? "", desdeMes: n.desdeMes ? String(n.desdeMes) : "", hastaMes: n.hastaMes ? String(n.hastaMes) : "",
    minimo: sinCero(n.minimo), maximo: sinCero(n.maximo), stockSeguridad: sinCero(n.stockSeguridad), puntoPedido: texto(n.puntoPedido), plazoEntregaDias: texto(n.plazoEntregaDias), multiplo: sinCero(n.multiplo),
    reponer: n.reponer, almacenOrigenId: n.almacenOrigenId ?? "", proveedorId: n.proveedorId ?? "",
  }));

const cuerpo = (filas: FilaNivel[]) =>
  filas.map((f) => ({
    almacenId: f.almacenId || null, desdeMes: f.desdeMes ? Number(f.desdeMes) : null, hastaMes: f.hastaMes ? Number(f.hastaMes) : null,
    minimo: numeroDeTexto(f.minimo) ?? 0, maximo: numeroDeTexto(f.maximo) ?? 0, stockSeguridad: numeroDeTexto(f.stockSeguridad) ?? 0, puntoPedido: numeroDeTexto(f.puntoPedido),
    plazoEntregaDias: numeroDeTexto(f.plazoEntregaDias), multiplo: numeroDeTexto(f.multiplo) ?? 0,
    reponer: f.reponer, almacenOrigenId: f.reponer === "Traspaso" ? f.almacenOrigenId || null : null, proveedorId: f.reponer === "Compra" ? f.proveedorId || null : null,
  }));

const NUMEROS: [keyof FilaNivel, string][] = [
  ["minimo", "El stock mínimo"], ["maximo", "El stock máximo"], ["stockSeguridad", "El stock de seguridad"], ["puntoPedido", "El punto de pedido"], ["plazoEntregaDias", "El plazo"], ["multiplo", "El múltiplo"],
];
const valeEn = (f: FilaNivel, mes: number) => {
  const desde = Number(f.desdeMes), hasta = Number(f.hastaMes);
  return !f.desdeMes || (desde <= hasta ? mes >= desde && mes <= hasta : mes >= desde || mes <= hasta);
};

/** Qué le falta a un nivel o con cuál de los otros se pisa, o null si vale. */
export function revisarNivel(f: FilaNivel, otras: FilaNivel[], nombreAlmacen: (id: string) => string): string | null {
  for (const [campo, nombre] of NUMEROS) {
    const escrito = f[campo].trim();
    const numero = numeroDeTexto(escrito);
    if (escrito && (numero === null || numero < 0)) return `${nombre} no es una cantidad.`;
    if (campo === "plazoEntregaDias" && numero !== null && !Number.isInteger(numero)) return "El plazo se cuenta en días enteros.";
  }
  const [n] = cuerpo([f]);
  if (n.maximo > 0 && n.maximo < n.minimo) return "El stock máximo debe ser mayor o igual que el mínimo.";
  if (n.maximo > 0 && n.maximo < (n.puntoPedido ?? 0)) return "El stock máximo debe ser mayor o igual que el punto de pedido.";
  if (!f.desdeMes !== !f.hastaMes) return "Una temporada va de un mes a otro: indica los dos.";
  if (f.reponer === "Traspaso" && !f.almacenId) return "Lo de toda la empresa se repone comprando: un traspaso es para un almacén.";
  if (f.reponer === "Traspaso" && (!f.almacenOrigenId || f.almacenOrigenId === f.almacenId)) return "Indica de qué otro almacén se trae.";
  const suyas = otras.filter((o) => o.clave !== f.clave && o.almacenId === f.almacenId && !o.desdeMes === !f.desdeMes);
  if (suyas.length === 0) return null;
  const donde = f.almacenId ? nombreAlmacen(f.almacenId) : "toda la empresa";
  if (!f.desdeMes) return `Ya hay un nivel para ${donde} todo el año: cámbialo, o ponle a este una temporada.`;
  const mes = MESES.findIndex((_, i) => valeEn(f, i + 1) && suyas.some((o) => valeEn(o, i + 1)));
  return mes < 0 ? null : `Ya hay un nivel para ${donde} en ${MESES[mes]}.`;
}

/** Con cuánto se repone, dicho para la tabla. */
export const conCuanto = (f: FilaNivel, unidad: string) => (f.puntoPedido.trim() ? cantidadCon(numeroDeTexto(f.puntoPedido) ?? 0, unidad) : "Según el consumo");

const esLista = (n: unknown): n is NivelStock[] => Array.isArray(n);

/** Estado de los niveles por almacén en la ficha del artículo: lo leído, lo escrito y cómo se guarda. */
export function useNivelesStock(id?: string, copiaDe?: string) {
  const ve = sesion.tienePermiso("inventario.leer");
  const [leidos, setLeidos] = useState<NivelStock[] | null>(null);
  const [fallo, setFallo] = useState(false);
  const [filas, setFilasLeidas] = useState<FilaNivel[]>([]);
  const editado = useRef(false);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);

  useEffect(() => {
    if (ve) api.get<Almacen[]>("/inventario/almacenes").then((l) => setAlmacenes(Array.isArray(l) ? l : [])).catch(() => setAlmacenes([]));
  }, [ve]);
  useEffect(() => {
    const deQuien = id ?? copiaDe;
    if (!ve || !deQuien) return;
    let vigente = true;
    setFallo(false);
    api.get<NivelStock[]>(`/inventario/niveles-stock/productos/${deQuien}`)
      .then((n) => {
        if (!vigente) return;
        const niveles = esLista(n) ? n : [];
        if (id) setLeidos(niveles);
        if (!editado.current) setFilasLeidas(filasNiveles(niveles));
      })
      .catch(() => vigente && setFallo(!!id));
    return () => {
      vigente = false;
    };
  }, [ve, id, copiaDe]);

  const cambia = JSON.stringify(cuerpo(filas)) !== JSON.stringify(cuerpo(filasNiveles(leidos ?? [])));
  return {
    ve,
    puede: sesion.tienePermiso("inventario.gestionar"),
    fallo,
    cargando: ve && !!id && !leidos && !fallo,
    filas,
    almacenes,
    setFilas(nuevas: FilaNivel[]) {
      editado.current = true;
      setFilasLeidas(nuevas);
    },
    async guardar(idGuardado: string) {
      if (!cambia || fallo) return;
      const n = await api.put<NivelStock[]>(`/inventario/niveles-stock/productos/${idGuardado}`, { niveles: cuerpo(filas) });
      if (!esLista(n)) return;
      editado.current = false;
      setLeidos(n);
      setFilasLeidas(filasNiveles(n));
    },
  };
}
export type EstadoNiveles = ReturnType<typeof useNivelesStock>;
