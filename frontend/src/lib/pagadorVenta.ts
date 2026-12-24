// A quién se factura un documento de venta: al cliente que lo recibe o a otro, que es quien lo paga. De él son el IVA, el recargo de equivalencia y la forma de pago.
import { useCallback, useEffect, useMemo, useState } from "react";
import type { Articulo } from "./articulos";
import { NINGUNO } from "./cabeceraVenta";
import type { ControlCargos } from "./cargosVenta";
import { api } from "./cliente";
import { EURO } from "./divisas";
import { ivaGeneral, type Impuesto } from "./impuestos";
import type { DocumentoRecuperable, LineaEnAlbaran } from "./lineasAlbaran";
import { ivaDelRegimen, type IvaRegimen, type TipoIvaEmpresa } from "./regimenIva";
import type { Cliente } from "./tipos";

/** Un cliente, con lo justo para nombrarlo. */
export interface ClientePagador { id: string; nombre: string }

/** Cómo se manda: «al mismo cliente» se dice, para que no se ponga el de su ficha. */
export const aQuienSeFactura = (facturarAId: string) => facturarAId || NINGUNO;

/**
 * Quién paga un documento que se está escribiendo, con su IVA y cómo paga.
 * @param facturarAId El elegido. Vacío: el propio cliente.
 * @param sabido Quién lo pagaba al empezar y cómo paga: no hace falta volver a preguntarlo.
 */
export function usePagador(facturarAId: string, cliente: Cliente | null, tiposIva: readonly TipoIvaEmpresa[], sabido: { otro?: ClientePagador | null; formaPago?: string | null } | null) {
  const [ficha, setFicha] = useState<Cliente | null>(null);
  const [forma, setForma] = useState<{ de: string; nombre: string | null } | null>(null);
  useEffect(() => {
    if (!facturarAId) return;
    let vigente = true;
    api.get<Cliente>(`/clientes/${facturarAId}`).then((c) => vigente && setFicha(c ?? null)).catch(() => undefined);
    return () => { vigente = false; };
  }, [facturarAId]);
  const deOtro = ficha?.id === facturarAId ? ficha : null;

  // Solo hay que preguntar cómo paga si se ha elegido a otro.
  const id = facturarAId || cliente?.id || "";
  const yaSeSabe = !sabido || (sabido.otro?.id ?? "") === facturarAId;
  useEffect(() => {
    if (yaSeSabe || !id) return;
    let vigente = true;
    api.get<{ formaPago: ClientePagador | null }>(`/ventas/forma-pago/${id}`).then((r) => vigente && setForma({ de: id, nombre: r?.formaPago?.nombre ?? null })).catch(() => undefined);
    return () => { vigente = false; };
  }, [id, yaSeSabe]);

  const paga = facturarAId ? deOtro : cliente;
  const ivaRegimen = useMemo(() => ivaDelRegimen(paga?.regimenIva, tiposIva), [paga, tiposIva]);
  const otro = !facturarAId ? null : deOtro ?? (sabido?.otro?.id === facturarAId ? sabido.otro : { id: facturarAId, nombre: "" });
  return {
    /** El que lo paga, si no es el que lo recibe. */
    otro: otro as ClientePagador | null,
    ivaRegimen,
    conRecargo: !!paga?.recargoEquivalencia,
    /** En la que se le hacen los documentos. Null mientras no se sabe. */
    divisa: paga ? paga.divisa ?? EURO : null,
    formaPago: yaSeSabe ? sabido?.formaPago : forma?.de === id ? forma.nombre : null,
  };
}
export type PagadorDeVenta = ReturnType<typeof usePagador>;

/**
 * Las líneas para otro pagador al que no le va igual el IVA: a las que ya lo traían puesto se les vuelve a poner. La que iba con el del régimen del de antes lleva el de su artículo.
 * @param antes El IVA del régimen del que lo iba a pagar.
 * @param suyos El IVA de cada artículo.
 */
export const lineasConOtroIva = (lineas: LineaEnAlbaran[], antes: IvaRegimen | null, suyos: ReadonlyMap<string, string>, general: string): LineaEnAlbaran[] => lineas.map((l) =>
  l.facturada > 0 || l.movida ? l : { ...l, ivaDeNuevo: true, codigoIva: antes && l.codigoIva === antes.codigo ? suyos.get(l.productoId) ?? general : l.codigoIva });

/** Elige a quién se factura. Si no le va igual el IVA que al de antes, se les pone de nuevo a las líneas y a los cargos. */
export function useCambioDePagador({ form, poner, setLineas, cargos, cliente, actual, tiposIva, impuestos }: {
  form: { lineas: LineaEnAlbaran[] };
  poner: (cambio: { facturarAId: string }) => void;
  setLineas: (cambio: (antes: LineaEnAlbaran[]) => LineaEnAlbaran[]) => void;
  cargos: Pick<ControlCargos, "cambiar">;
  cliente: Cliente | null;
  actual: PagadorDeVenta;
  tiposIva: readonly TipoIvaEmpresa[];
  impuestos: Impuesto[];
}) {
  const antes = actual.ivaRegimen;
  const { lineas } = form;
  const { cambiar } = cargos;
  return useCallback(async (otro: Cliente | null) => {
    const paga = otro ?? cliente;
    if (paga && ivaDelRegimen(paga.regimenIva, tiposIva)?.codigo !== antes?.codigo) {
      const ids = antes ? [...new Set(lineas.filter((l) => l.productoId && l.codigoIva === antes.codigo).map((l) => l.productoId))] : [];
      const articulos = await Promise.all(ids.map((id) => api.get<Articulo>(`/productos/${id}`).catch(() => null)));
      const suyos = new Map(articulos.flatMap((a) => (a?.codigoIva ? [[a.id, a.codigoIva] as const] : [])));
      const general = ivaGeneral(impuestos);
      setLineas((ls) => lineasConOtroIva(ls, antes, suyos, general));
      if (antes) cambiar((cs) => cs.map((c) => (c.codigoIva === antes.codigo ? { ...c, codigoIva: general } : c)));
    }
    poner({ facturarAId: otro?.id ?? "" });
  }, [lineas, poner, setLineas, cambiar, cliente, antes, tiposIva, impuestos]);
}

/** «El pedido 22 iba a facturarse a Central SA.» Vacío si todo lo que se junta lo paga quien se ha elegido. */
export function avisoOtrosPagadores(lineas: Pick<LineaEnAlbaran, "origen">[], documentos: DocumentoRecuperable[], facturarAId: string): string {
  const puestos = new Set(lineas.map((l) => l.origen?.id));
  const de = documentos.filter((d) => puestos.has(d.id) && (d.facturarA?.id ?? "") !== facturarAId);
  return de.map((d) => `El ${d.tipo.toLowerCase()} ${d.numeroCompleto} iba a facturarse a ${d.facturarA?.nombre ?? "este mismo cliente"}.`).join(" ");
}
