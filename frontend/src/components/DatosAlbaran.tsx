import { useEffect, useState } from "react";
import type { FormularioAlbaran } from "../lib/albaranesVenta";
import { leerAlmacenes } from "../lib/almacenes";
import { useCentrosCoste } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { INCOTERMS, PORTES } from "../lib/comercioExterior";
import type { Almacen } from "../lib/movimientosStock";
import type { CondicionPortes, Opcion } from "../lib/tipos";
import type { Transportista } from "../lib/transportistas";
import { SelectorCentroCoste } from "./CentroCoste";
import { DireccionEnvio } from "./DireccionEnvio";
import { Campo, SelectorMaestro } from "./Ficha";

interface Props {
  form: FormularioAlbaran;
  set: <K extends keyof FormularioAlbaran>(campo: K, valor: FormularioAlbaran[K]) => void;
  maestros: ReturnType<typeof useMaestrosAlbaran>;
}

/** Los maestros que se eligen en la cabecera de un albarán. */
export function useMaestrosAlbaran(activo: boolean) {
  const [comerciales, setComerciales] = useState<Opcion[]>([]);
  const [transportistas, setTransportistas] = useState<Transportista[]>([]);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const centros = useCentrosCoste();
  useEffect(() => {
    if (!activo) return;
    api.get<Opcion[]>("/comerciales").then((l) => setComerciales(Array.isArray(l) ? l : [])).catch(() => undefined);
    api.get<Transportista[]>("/transportistas").then((l) => setTransportistas(Array.isArray(l) ? l : [])).catch(() => undefined);
    void leerAlmacenes().then(setAlmacenes);
  }, [activo]);
  return { comerciales, transportistas, almacenes, centros };
}

/** De un albarán: el día, de dónde sale, quién lo vendió y con qué referencia. */
export function CamposAlbaran({ form, set, maestros, suAlmacen = "", almacenFijo }: Props & {
  /** El almacén con el que se guardó: se cambia por otro, pero ya no se deja sin decir. */
  suAlmacen?: string;
  almacenFijo?: boolean;
}) {
  const { almacenes, comerciales, centros } = maestros;
  // El suyo se ofrece aunque ya no sirva ventas.
  const elegibles = almacenes.filter((a) => a.id === form.almacenId || a.id === suAlmacen || (a.sirveVentas !== false && !a.bloqueado && a.tipo !== "Transito"));
  return (
    <div className="rejilla">
      <Campo etiqueta="Fecha" id="av_fecha"><input id="av_fecha" type="date" value={form.fecha} onChange={(e) => set("fecha", e.target.value)} /></Campo>
      {almacenes.length > 1 && (
        <Campo etiqueta="Almacén" id="av_almacen">
          <select id="av_almacen" value={form.almacenId} disabled={almacenFijo} onChange={(e) => set("almacenId", e.target.value)}>
            {!suAlmacen && <option value="">De donde lo haya</option>}
            {elegibles.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
          </select>
        </Campo>
      )}
      <Campo etiqueta="Referencia" id="av_ref"><input id="av_ref" maxLength={100} value={form.referencia} onChange={(e) => set("referencia", e.target.value)} /></Campo>
      <Campo etiqueta="Comercial" id="av_comercial"><SelectorMaestro id="av_comercial" valor={form.comercialId} opciones={comerciales} onCambio={(v) => set("comercialId", v)} vacioTexto="Sin comercial" /></Campo>
      {(centros.length > 0 || form.centroCosteId) && (
        <Campo etiqueta="Centro de coste" id="av_centro"><SelectorCentroCoste id="av_centro" centros={centros} valor={form.centroCosteId} onCambio={(v) => set("centroCosteId", v)} vacio="El de cada artículo" /></Campo>
      )}
    </div>
  );
}

/** Adónde va, quién lo lleva y en qué condiciones. */
export function CamposEnvio({ form, set, maestros: { transportistas }, direcciones }: Props & { direcciones: string[] }) {
  const transportista = transportistas.find((x) => x.id === form.transportistaId);
  const matriculas = (transportista?.vehiculos ?? []).filter((v) => v.activo).map((v) => v.matricula);
  const conductores = (transportista?.conductores ?? []).filter((c) => c.activo).map((c) => c.nombre);
  return (
    <div className="rejilla">
      <Campo etiqueta="Dirección de envío" id="av_dir" ancho={6}><DireccionEnvio id="av_dir" valor={form.direccionEnvio} direcciones={direcciones} onCambio={(v) => set("direccionEnvio", v)} /></Campo>
      <Campo etiqueta="Transportista" id="av_transp" ancho={3}><SelectorMaestro id="av_transp" valor={form.transportistaId} opciones={transportistas} onCambio={(v) => set("transportistaId", v)} vacioTexto="Sin transportista" /></Campo>
      <Campo etiqueta="Portes" id="av_portes" ancho={3}>
        <select id="av_portes" value={form.portes} onChange={(e) => set("portes", e.target.value as CondicionPortes)}>{PORTES.map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}</select>
      </Campo>
      <Campo etiqueta="Matrícula" id="av_matricula" ancho={3}>
        <input id="av_matricula" maxLength={20} list="av_matriculas" value={form.matricula} onChange={(e) => set("matricula", e.target.value)} />
        <datalist id="av_matriculas">{matriculas.map((m) => <option key={m} value={m} />)}</datalist>
      </Campo>
      <Campo etiqueta="Conductor" id="av_conductor" ancho={3}>
        <input id="av_conductor" maxLength={120} list="av_conductores" value={form.conductor} onChange={(e) => set("conductor", e.target.value)} />
        <datalist id="av_conductores">{conductores.map((c) => <option key={c} value={c} />)}</datalist>
      </Campo>
      <Campo etiqueta="Sale el" id="av_salida"><input id="av_salida" type="date" value={form.fechaSalida} onChange={(e) => set("fechaSalida", e.target.value)} /></Campo>
      <Campo etiqueta="Llega el" id="av_llegada"><input id="av_llegada" type="date" value={form.fechaLlegada} onChange={(e) => set("fechaLlegada", e.target.value)} /></Campo>
      <Campo etiqueta="Incoterm" id="av_incoterm">
        <select id="av_incoterm" value={form.incoterm} onChange={(e) => set("incoterm", e.target.value)}>
          <option value="">Sin Incoterm</option>
          {INCOTERMS.map((i) => <option key={i.codigo} value={i.codigo}>{i.codigo} · {i.nombre}</option>)}
        </select>
      </Campo>
      <Campo etiqueta="Bultos" id="av_bultos"><input id="av_bultos" type="number" min={0} step={1} className="num" value={form.bultos} onChange={(e) => set("bultos", e.target.value)} /></Campo>
      <Campo etiqueta="Peso en kg" id="av_peso"><input id="av_peso" type="number" min={0} step="any" className="num" value={form.pesoKg} onChange={(e) => set("pesoKg", e.target.value)} /></Campo>
    </div>
  );
}

export function CamposNotas({ form, set }: Omit<Props, "maestros">) {
  return (
    <div className="rejilla">
      <Campo etiqueta="Observaciones que salen en el albarán y en su factura" id="av_obs" ancho={6}><textarea id="av_obs" rows={5} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} /></Campo>
      <Campo etiqueta="Notas internas" id="av_notas" ancho={6}><textarea id="av_notas" rows={5} value={form.notasInternas} onChange={(e) => set("notasInternas", e.target.value)} /></Campo>
    </div>
  );
}
