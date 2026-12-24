import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { nombreMetodo } from "../lib/existencias";
import { eur, eurPrecio, fecha } from "../lib/format";
import { hoyIso, inicioDeMes } from "../lib/hoy";
import {
  claveExistencia, describirExistencia, sumarLeido,
  type ArticuloStock, type Consumo, type CosteSalida, type DestinosConsumo, type Existencia,
} from "../lib/movimientosStock";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";
import { DataTable, type Columna } from "./DataTable";
import { Campo } from "./Ficha";
import { LectorCodigos } from "./LectorCodigos";
import { Modal } from "./Modal";

/** Lista de consumos internos de un periodo, con su coste y su destino. Se pueden anular. */
export function ConsumosInternos({ version, onAnulado }: { version: number; onAnulado: () => void }) {
  const toast = useToast();
  const ir = useIr();
  const puede = sesion.tienePermiso("inventario.gestionar");
  const [desde, setDesde] = useState(() => inicioDeMes(hoyIso()));
  const [hasta, setHasta] = useState(hoyIso);
  const [consumos, setConsumos] = useState<Consumo[] | null>(null);
  const [error, setError] = useState("");
  const [anulando, setAnulando] = useState("");

  const cargar = useCallback(() => {
    let vigente = true;
    const periodo = [desde && `desde=${desde}`, hasta && `hasta=${hasta}`].filter(Boolean).join("&");
    api.get<Consumo[]>(`/inventario/consumos${periodo && `?${periodo}`}`)
      .then((l) => { if (vigente) { setConsumos(Array.isArray(l) ? l : []); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [desde, hasta]);
  useEffect(cargar, [cargar, version]);

  async function anular(c: Consumo) {
    const vuelve = `${cantidadCon(c.cantidad, c.unidad)} de ${c.articulo}`;
    if (!window.confirm(`¿Anular el consumo de ${vuelve}? Vuelve a ${c.almacen}${c.proyecto ? " y se descuenta del proyecto" : ""}. Si está contabilizado, se genera el asiento contrario.`)) return;
    setAnulando(c.id);
    try {
      await api.post(`/inventario/consumos/${c.id}/anular`);
      toast(`Consumo anulado: ${vuelve} ha vuelto a ${c.almacen}.`, "ok");
      cargar();
      onAnulado();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se ha podido anular.", "err");
    } finally {
      setAnulando("");
    }
  }

  const columnas: Columna<Consumo>[] = [
    { clave: "fecha", titulo: "Fecha", render: (c) => fecha(c.fecha) },
    { clave: "articulo", titulo: "Artículo", render: (c) => <><strong>{c.articulo}</strong> <span className="muted mono">{c.articuloReferencia}</span></> },
    { clave: "cantidad", titulo: "Cantidad", numerica: true, valor: (c) => c.cantidad, render: (c) => cantidadCon(c.cantidad, c.unidad) },
    { clave: "coste", titulo: "Coste unitario", numerica: true, valor: (c) => c.costeUnitario, render: (c) => eurPrecio(c.costeUnitario) },
    // Lo anulado no cuenta en el total: volvió al almacén.
    { clave: "importe", titulo: "Importe", numerica: true, valor: (c) => (c.anuladoEl ? 0 : c.importe), render: (c) => (c.anuladoEl ? <s className="muted">{eur(c.importe)}</s> : <strong>{eur(c.importe)}</strong>), suma: (t) => eur(t) },
    { clave: "centro", titulo: "Centro de coste", filtro: "opciones", render: (c) => c.centroCoste },
    { clave: "proyecto", titulo: "Proyecto", filtro: "opciones", render: (c) => c.proyecto },
    { clave: "motivo", titulo: "Motivo", render: (c) => c.motivo },
    { clave: "referencia", titulo: "Referencia", valor: (c) => c.referencia ?? "", render: (c) => (c.documentoId && ir ? <button type="button" className="enlace" onClick={() => ir(`/documentos-almacen/${c.documentoId}`)}>{c.referencia ?? "Ver el documento"}</button> : c.referencia) },
    { clave: "origen", titulo: "Origen", render: (c) => [c.almacen, c.lote && `lote ${c.lote}`].filter(Boolean).join(" · ") },
    ...(puede || consumos?.some((c) => c.anuladoEl) ? [{
      clave: "acciones", titulo: "",
      render: (c: Consumo) => c.anuladoEl
        ? <span className="pill err">Anulado el {fecha(c.anuladoEl)}</span>
        : c.documentoId ? null : puede && <button type="button" className="btn small ghost" disabled={!!anulando} aria-label={`Anular el consumo de ${c.articulo} del ${fecha(c.fecha)}`} onClick={() => anular(c)}>{anulando === c.id ? "Anulando…" : "Anular"}</button>,
    }] : []),
  ];

  return (
    <div className="tarjeta-lista">
      <div className="cabecera-tarjeta en-linea periodo">
        <Campo etiqueta="Desde" id="cn_desde"><input id="cn_desde" type="date" value={desde} onChange={(e) => setDesde(e.target.value)} /></Campo>
        <Campo etiqueta="Hasta" id="cn_hasta"><input id="cn_hasta" type="date" value={hasta} onChange={(e) => setHasta(e.target.value)} /></Campo>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {consumos === null ? !error && <p className="vacio-ficha">Cargando…</p> : (
        <DataTable nombres={["consumo", "consumos"]} exportarComo="consumos-internos" columnas={columnas} filas={consumos} claveFila={(c) => c.id} vacio="No hay consumos en estas fechas." />
      )}
    </div>
  );
}

interface PropsAlta {
  articulos: ArticuloStock[];
  /** Almacén que se está viendo: se propone lo que haya en él. */
  almacenId: string;
  /** Artículo de partida (desde su línea de existencias). */
  inicial?: Existencia;
  onRegistrado: (mensaje: string) => void;
  onCerrar: () => void;
}

/** Registrar un consumo: qué sale, de dónde y para quién; enseña a qué coste antes de guardarlo. */
export function NuevoConsumo({ articulos, almacenId, inicial, onRegistrado, onCerrar }: PropsAlta) {
  const conStock = useMemo(() => articulos.filter((a) => a.controlarStock !== false), [articulos]);
  const [form, setForm] = useState({
    productoId: inicial?.productoId ?? "", lote: inicial?.lote ?? "", cantidad: "", fecha: hoyIso(), coste: "", proyectoId: "", motivo: "", referencia: "",
  });
  // El centro por defecto y el elegido, cada uno del artículo con el que se vio; elegir "" es que no vaya a ninguno.
  const [centroArticulo, setCentroArticulo] = useState({ productoId: "", centro: "" });
  const [centroElegido, setCentroElegido] = useState<{ productoId: string; centro: string } | null>(null);
  const [origen, setOrigen] = useState(inicial ? claveExistencia(inicial) : "");
  const [existencias, setExistencias] = useState<Existencia[] | null>(null);
  const [destinos, setDestinos] = useState<DestinosConsumo>({ centros: [], proyectos: [] });
  const [salida, setSalida] = useState<CosteSalida | null>(null);

  const { productoId, lote } = form;
  const cuantos = Number(form.cantidad) || 0;
  const articulo = articulos.find((a) => a.id === productoId);
  const poner = (campo: keyof typeof form) => (e: { target: { value: string } }) => setForm((f) => ({ ...f, [campo]: e.target.value }));

  useEffect(() => {
    api.get<DestinosConsumo>("/inventario/consumos/destinos").then((d) => d?.centros && setDestinos(d)).catch(() => undefined);
  }, []);
  useEffect(() => {
    setExistencias(null);
    if (!productoId) return;
    let vigente = true;
    api.get<Existencia[]>(`/inventario/stock/producto/${productoId}`)
      .then((l) => vigente && setExistencias((Array.isArray(l) ? l : []).filter((e) => e.cantidad > 0)))
      .catch(() => vigente && setExistencias([]));
    return () => {
      vigente = false;
    };
  }, [productoId]);
  // Lo elegido; si no hay nada elegido (o no es de este artículo), lo que encaje mejor: el lote leído y el almacén a la vista.
  const elegida = existencias?.find((e) => claveExistencia(e) === origen)
    ?? existencias?.find((e) => (!lote || e.lote === lote) && e.almacenId === almacenId)
    ?? existencias?.find((e) => !lote || e.lote === lote);

  // El centro que se propone es el del artículo o, si no tiene, el del almacén del que sale.
  const saleDe = elegida?.almacenId;
  useEffect(() => {
    setSalida(null);
    if (!productoId) return;
    let vigente = true;
    api.get<CosteSalida>(`/inventario/coste/${productoId}?cantidad=${cuantos > 0 ? cuantos : 1}${saleDe ? `&almacenId=${saleDe}` : ""}`).then((c) => {
      if (!vigente) return;
      setSalida(c);
      setCentroArticulo({ productoId, centro: c?.centroCosteId ?? "" });
    }).catch(() => undefined);
    return () => {
      vigente = false;
    };
  }, [productoId, cuantos, saleDe]);

  const elegido = centroElegido?.productoId === productoId ? centroElegido.centro : null;
  const centroCosteId = elegido ?? (centroArticulo.productoId === productoId ? centroArticulo.centro : "");

  async function registrar() {
    if (!productoId) throw new Error("Selecciona un artículo.");
    if (!elegida) throw new Error(lote ? `No hay existencias del lote ${lote}.` : "Este artículo no tiene existencias.");
    if (!(cuantos > 0)) throw new Error("Indica una cantidad mayor que cero.");
    const r = await api.post<{ importe: number }>("/inventario/consumo", {
      productoId, almacenId: elegida.almacenId, ubicacionId: elegida.ubicacionId, lote: elegida.lote, cantidad: cuantos, fecha: form.fecha || null,
      costeUnitario: form.coste.trim() ? Number(form.coste) : null, centroCosteId: centroCosteId || null, sinCentro: elegido === "", proyectoId: form.proyectoId || null,
      motivo: form.motivo.trim() || null, referencia: form.referencia.trim() || null,
    });
    onRegistrado(`Consumo registrado: ${cantidadCon(cuantos, articulo?.unidad)} de ${articulo?.nombre ?? "artículo"} por ${eur(r.importe)}.`);
  }

  const coste = form.coste.trim() ? Number(form.coste) : salida?.costeUnitario;
  const deQue = form.coste.trim() ? "indicado" : salida ? nombreMetodo(salida.metodo) : "";
  return (
    <Modal titulo="Consumo interno" ancho={680} textoGuardar="Registrar" onGuardar={registrar} onCerrar={onCerrar}>
      <LectorCodigos textoBoton="Leer" onLeido={(l) => { sumarLeido(setForm)(l); setOrigen(""); }} />
      <div className="rejilla">
        <Campo etiqueta="Artículo" id="cs_prod" ancho={4}>
          <select id="cs_prod" value={productoId} onChange={(e) => { setForm((f) => ({ ...f, productoId: e.target.value, lote: "" })); setOrigen(""); }}>
            <option value="">Selecciona un artículo</option>
            {conStock.map((p) => <option key={p.id} value={p.id}>{p.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Fecha" id="cs_fecha"><input id="cs_fecha" type="date" value={form.fecha} onChange={poner("fecha")} /></Campo>
        <Campo etiqueta="Origen" id="cs_origen" ancho={4}>
          <select id="cs_origen" value={elegida ? claveExistencia(elegida) : ""} disabled={!existencias?.length} onChange={(e) => setOrigen(e.target.value)}>
            {!elegida && <option value="">{productoId && existencias ? "Sin existencias" : ""}</option>}
            {existencias?.map((e) => <option key={claveExistencia(e)} value={claveExistencia(e)}>{describirExistencia(e, articulo?.unidad)}</option>)}
          </select>
        </Campo>
        <Campo etiqueta={`Cantidad${articulo?.unidad ? ` (${articulo.unidad})` : ""}`} id="cs_cant">
          <input id="cs_cant" type="number" step="0.001" min="0" value={form.cantidad} onChange={poner("cantidad")} />
        </Campo>
        <Campo etiqueta="Centro de coste" id="cs_centro" ancho={3}>
          <select id="cs_centro" value={centroCosteId} onChange={(e) => setCentroElegido({ productoId, centro: e.target.value })}>
            <option value="">Sin centro</option>
            {destinos.centros.map((c) => <option key={c.id} value={c.id}>{c.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Proyecto" id="cs_proyecto" ancho={3}>
          <select id="cs_proyecto" value={form.proyectoId} onChange={poner("proyectoId")}>
            <option value="">Sin proyecto</option>
            {destinos.proyectos.map((p) => <option key={p.id} value={p.id}>{p.nombre}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Motivo" id="cs_motivo" ancho={4}><input id="cs_motivo" maxLength={200} value={form.motivo} onChange={poner("motivo")} /></Campo>
        <Campo etiqueta="Referencia" id="cs_ref"><input id="cs_ref" maxLength={120} value={form.referencia} onChange={poner("referencia")} /></Campo>
        <Campo etiqueta="Otro coste unitario (€)" id="cs_coste"><input id="cs_coste" type="number" step="0.0001" min="0" value={form.coste} onChange={poner("coste")} /></Campo>
      </div>
      {productoId && coste !== undefined && (
        <p className="nota-campo">Coste unitario {eurPrecio(coste)} ({deQue}){cuantos > 0 && <>. Importe del consumo: <strong>{eur(Math.round(cuantos * coste * 100) / 100)}</strong></>}</p>
      )}
    </Modal>
  );
}
