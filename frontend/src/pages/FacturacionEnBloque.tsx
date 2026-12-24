import { Fragment, useEffect, useMemo, useState } from "react";
import { AvanceBloque } from "../components/AvanceBloque";
import { Confirmacion } from "../components/BajaTercero";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { EnSuMoneda } from "../components/CampoDivisa";
import { PERMISO_FORZAR_RIESGO } from "../components/ControlRiesgo";
import { DocumentosJuntos } from "../components/DocumentosJuntos";
import { Enlace } from "../components/Enlace";
import { SelectorMaestro } from "../components/Ficha";
import { CampoSerie } from "../components/SelectorSerie";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { CABECERA_FORZAR_RIESGO } from "../lib/api";
import { api } from "../lib/cliente";
import {
  AGRUPACIONES_FACTURA, cuerpoPropuesta, DE_CADA_VEZ, filtrosFacturacion, marcadaDeEntrada, PERIODICIDADES_FACTURA, periodoEnPalabras,
  type AgrupacionFactura, type FacturaDeBloque, type FacturaPropuesta, type FiltrosFacturacion, type PeriodicidadFactura, type PropuestaFacturacion,
} from "../lib/facturacionBloque";
import { eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { leerLista, leerMaestrosFiltro, SIN_MAESTROS_FILTRO, type MaestrosFiltro, type Opcion } from "../lib/maestrosFiltro";
import { idsDe } from "../lib/documentosPendientes";
import { useConsulta } from "../lib/ruta";
import { useSeriesElegibles } from "../lib/series";
import { sesion } from "../lib/sesion";
import { useTandas, type Proceso } from "../lib/tandas";

interface Maestros extends MaestrosFiltro { formas: Opcion[] }
const SIN_MAESTROS: Maestros = { ...SIN_MAESTROS_FILTRO, formas: [] };

const facturas = (n: number) => (n === 1 ? "1 factura" : `${n} facturas`);

/**
 * Factura de una vez los albaranes pendientes, como pide la ficha de cada cliente. Enseña las facturas que saldrían, con sus albaranes, importes y avisos;
 * se emiten las marcadas, cada una por su cuenta.
 */
export function FacturacionEnBloque() {
  const inicial = useConsulta();
  const [filtros, setFiltros] = useState<FiltrosFacturacion>(filtrosFacturacion);
  /** Los elegidos en otra pantalla. */
  const [solo, setSolo] = useState<string[]>(() => idsDe(inicial.get("albaranes")));
  const [cliente, setCliente] = useState("");
  const [mas, setMas] = useState(false);
  const [fuera, setFuera] = useState<string[]>([]);
  const [forzar, setForzar] = useState(false);
  const [maestros, setMaestros] = useState<Maestros>(SIN_MAESTROS);
  const [propuesta, setPropuesta] = useState<PropuestaFacturacion | null>(null);
  const [calculando, setCalculando] = useState(true);
  const [error, setError] = useState("");
  /** Las que se han marcado o desmarcado a mano; las demás, según su periodo. */
  const [elegidas, setElegidas] = useState<Record<string, boolean>>({});
  const [abiertas, setAbiertas] = useState<Set<string>>(new Set());
  const [confirmando, setConfirmando] = useState(false);
  const [vez, setVez] = useState(0);
  const elegibles = useSeriesElegibles("Factura");
  const emision = useTandas<FacturaPropuesta, FacturaDeBloque>(DE_CADA_VEZ);

  useEffect(() => {
    void Promise.all([leerMaestrosFiltro(), leerLista<Opcion>("/formas-pago?uso=cobros")])
      .then(([m, formas]) => setMaestros({ ...m, formas }));
  }, []);

  const viendoResultado = emision.proceso !== null;
  const cuerpo = useMemo(() => cuerpoPropuesta(filtros, fuera, solo), [filtros, fuera, solo]);
  useEffect(() => {
    if (viendoResultado) return;
    let vigente = true;
    setCalculando(true);
    const espera = setTimeout(() => {
      api.post<PropuestaFacturacion>("/albaranes-venta/facturacion/propuesta", cuerpo, forzar ? { ...CABECERA_FORZAR_RIESGO } : undefined)
        .then((p) => { if (vigente) { setPropuesta(p); setError(""); } })
        .catch((e: Error) => { if (vigente) { setPropuesta(null); setError(e.message); } })
        .finally(() => vigente && setCalculando(false));
    }, 250);
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
  }, [cuerpo, forzar, viendoResultado, vez]);

  const poner = (cambio: Partial<FiltrosFacturacion>) => setFiltros((f) => ({ ...f, ...cambio }));
  const propuestas = useMemo(() => propuesta?.facturas ?? [], [propuesta]);
  const marcadas = useMemo(() => new Set(propuestas.filter((f) => f.peticion !== null && (elegidas[f.clave] ?? marcadaDeEntrada(f))).map((f) => f.clave)), [propuestas, elegidas]);
  const seEmiten = propuestas.filter((f) => marcadas.has(f.clave));
  const importe = seEmiten.reduce((t, f) => t + (f.factura?.total ?? 0), 0);
  const marcar = (claves: string[], si: boolean) => setElegidas((antes) => ({ ...antes, ...Object.fromEntries(claves.map((c) => [c, si])) }));
  const abrir = (clave: string) => setAbiertas((antes) => marcarFilas(antes, [clave], !antes.has(clave)));
  const porRiesgo = propuestas.filter((f) => f.codigoImpedimento === "riesgo.superado").length;
  const puedeForzar = sesion.tienePermiso(PERMISO_FORZAR_RIESGO);
  const conMas = [filtros.desde, filtros.tipoCliente, filtros.zonaId, filtros.comercialId, filtros.almacenId, filtros.serie, filtros.formaPagoId].filter(Boolean).length;
  const enCurso = propuestas.filter((f) => f.peticion !== null && !f.periodoTerminado).length;

  function emitir() {
    setConfirmando(false);
    void emision.empezar(seEmiten, (tanda) => api.post<FacturaDeBloque[]>("/albaranes-venta/facturacion", tanda.map((f) => f.peticion), forzar ? { ...CABECERA_FORZAR_RIESGO } : undefined));
  }

  function otraVez() {
    emision.olvidar();
    setElegidas({});
    setVez((v) => v + 1);
  }

  if (emision.proceso) return <Resultado emision={emision.proceso} fechaEmision={propuesta?.fechaEmision ?? filtros.fechaEmision} onParar={emision.parar} onOtraVez={otraVez} />;

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Facturar en bloque</h1>
        <div className="acciones-lista">
          <button type="button" className="btn" disabled={calculando || seEmiten.length === 0} onClick={() => setConfirmando(true)}>{seEmiten.length === 0 ? "Emitir facturas" : `Emitir ${facturas(seEmiten.length)}`}</button>
        </div>
      </div>

      {solo.length > 0 && <p className="aviso" role="note">{solo.length === 1 ? "1 albarán seleccionado." : `${solo.length} albaranes seleccionados.`} <button type="button" className="enlace" onClick={() => setSolo([])}>Todos los pendientes</button></p>}
      <section className="tarjeta-lista tarjeta-seccion filtros-riesgo" aria-label="Albaranes a facturar">
        <div className="rejilla-filtros">
          <div className="campo"><label htmlFor="fb_fecha">Fecha de las facturas</label><input id="fb_fecha" type="date" max={hoyIso()} value={filtros.fechaEmision} onChange={(e) => poner({ fechaEmision: e.target.value })} /></div>
          <div className="campo"><label htmlFor="fb_hasta">Entregas hasta</label><input id="fb_hasta" type="date" max={filtros.fechaEmision || undefined} value={filtros.hasta || filtros.fechaEmision} onChange={(e) => poner({ hasta: e.target.value === filtros.fechaEmision ? "" : e.target.value })} /></div>
          <div className="campo">
            <label htmlFor="fb_cliente">Cliente</label>
            {filtros.clienteId
              ? <div className="elegido"><span>{cliente}</span> <button type="button" className="btn small terciario" onClick={() => poner({ clienteId: "" })}>Todos</button></div>
              : <BuscadorCliente id="fb_cliente" onElegir={(c) => { setCliente(c.nombre); poner({ clienteId: c.id }); }} />}
          </div>
          <div className="campo">
            <label htmlFor="fb_cada">Facturar a</label>
            <select id="fb_cada" value={filtros.periodicidad} onChange={(e) => poner({ periodicidad: e.target.value as "" | PeriodicidadFactura })}>
              <option value="">Con cualquier periodo</option>
              {PERIODICIDADES_FACTURA.map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="fb_como">Facturas de cada cliente</label>
            <select id="fb_como" value={filtros.agrupacion} onChange={(e) => poner({ agrupacion: e.target.value as "" | AgrupacionFactura })}>
              <option value="">Según la ficha del cliente</option>
              {AGRUPACIONES_FACTURA.map((a) => <option key={a.valor} value={a.valor}>{a.nombre}</option>)}
            </select>
          </div>
          {mas && (
            <>
              <div className="campo"><label htmlFor="fb_desde">Entregas desde</label><input id="fb_desde" type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></div>
              <div className="campo"><label htmlFor="fb_tipo">Tipo de cliente</label><SelectorMaestro id="fb_tipo" valor={filtros.tipoCliente} opciones={maestros.tipos} onCambio={(v) => poner({ tipoCliente: v })} vacioTexto="Todos" /></div>
              <div className="campo"><label htmlFor="fb_zona">Zona de reparto</label><SelectorMaestro id="fb_zona" valor={filtros.zonaId} opciones={maestros.zonas} onCambio={(v) => poner({ zonaId: v })} vacioTexto="Todas" /></div>
              <div className="campo"><label htmlFor="fb_comercial">Comercial</label><SelectorMaestro id="fb_comercial" valor={filtros.comercialId} opciones={maestros.comerciales} onCambio={(v) => poner({ comercialId: v })} vacioTexto="Todos" /></div>
              {maestros.almacenes.length > 1 && <div className="campo"><label htmlFor="fb_almacen">Almacén</label><SelectorMaestro id="fb_almacen" valor={filtros.almacenId} opciones={maestros.almacenes} onCambio={(v) => poner({ almacenId: v })} vacioTexto="Todos" /></div>}
              <CampoSerie id="fb_serie" elegibles={elegibles} deVarios="Según cliente" valor={filtros.serie} onCambio={(serie) => poner({ serie })} />
              <div className="campo"><label htmlFor="fb_forma">Forma de pago</label><SelectorMaestro id="fb_forma" valor={filtros.formaPagoId} opciones={maestros.formas} onCambio={(v) => poner({ formaPagoId: v })} vacioTexto="Según cliente" /></div>
            </>
          )}
        </div>
        <div className="opciones-riesgo">
          {(porRiesgo > 0 || forzar) && puedeForzar && <label className="casilla"><input type="checkbox" checked={forzar} onChange={(e) => setForzar(e.target.checked)} />Incluir clientes por encima del límite de riesgo</label>}
          <button type="button" className="btn small terciario" aria-expanded={mas} onClick={() => setMas(!mas)}>{mas ? "Menos opciones" : conMas > 0 ? `Más opciones (${conMas})` : "Más opciones"}</button>
        </div>
      </section>

      {error && <p className="aviso error" role="alert">{error}</p>}
      {propuesta?.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
      {propuesta && propuesta.sinPreparar > 0 && <p className="aviso" role="note">{facturas(propuesta.sinPreparar)} más sin preparar. Se preparan al emitir estas {propuestas.length}.</p>}
      {propuesta === null && !error && <p className="muted" role="status">Calculando las facturas…</p>}
      {propuesta && propuestas.length === 0 && <p className="vacio-ficha">{calculando ? "Calculando las facturas…" : "No hay albaranes pendientes de facturar con estos filtros."}</p>}

      {propuestas.length > 0 && (
        <>
          <div className="resumen-bloque" role="status">
            {calculando ? <span>Calculando las facturas…</span> : <span><strong>{seEmiten.length} de {facturas(propuestas.length)}</strong> · {eur(importe)}</span>}
            {!calculando && enCurso > 0 && <span className="muted">{enCurso === 1 ? "1 con periodo sin finalizar y posibles entregas pendientes. Selecciónala para emitirla ahora." : `${enCurso} con periodo sin finalizar y posibles entregas pendientes. Selecciónalas para emitirlas ahora.`}</span>}
          </div>
          <div className={`tarjeta-lista tabla-desplazable${calculando ? " calculando" : ""}`}>
            <table className="tabla-ficha tabla-bloque" aria-label="Facturas a emitir">
              <thead>
                <tr>
                  <th><MarcaFilas claves={propuestas.filter((f) => f.peticion !== null).map((f) => f.clave)} elegidos={marcadas} onMarcar={marcar} etiqueta="Emitir todas" /></th>
                  <th>Cliente</th><th>Entregas de</th><th>Albaranes</th><th className="num">Base</th><th className="num">Total</th><th>Vence</th>
                </tr>
              </thead>
              <tbody>
                {propuestas.map((f) => (
                  <FilaPropuesta key={f.clave} f={f} marcada={marcadas.has(f.clave)} abierta={abiertas.has(f.clave)} onMarcar={(si) => marcar([f.clave], si)} onAbrir={() => abrir(f.clave)} onDejar={(id) => setFuera((antes) => [...antes, id])} />
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}

      {propuesta && propuesta.fuera.length > 0 && (
        <section aria-label="Albaranes excluidos">
          <h2 className="seccion-ficha">{propuesta.fuera.length === 1 ? "1 albarán excluido" : `${propuesta.fuera.length} albaranes excluidos`}</h2>
          <div className="tarjeta-lista tabla-desplazable">
            <table className="tabla-ficha">
              <thead><tr><th>Albarán</th><th>Fecha</th><th>Cliente</th><th>Motivo</th><th aria-label="Acciones" /></tr></thead>
              <tbody>
                {propuesta.fuera.map((a) => (
                  <tr key={a.id}>
                    <td data-titulo="Albarán"><Enlace a={`/albaranes/${a.id}`} className="mono entero">{a.numeroCompleto}</Enlace></td>
                    <td data-titulo="Fecha">{fecha(a.fecha)}</td>
                    <td data-titulo="Cliente"><div>{a.clienteNombre}{a.entregadoA && <span className="dato-menor">Entregado a {a.entregadoA}</span>}</div></td>
                    <td data-titulo="Motivo">{a.motivo}</td>
                    <td className="num">{a.elegido && <button type="button" className="btn small terciario" onClick={() => setFuera((antes) => antes.filter((x) => x !== a.id))}>Volver a incluir</button>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      )}

      {confirmando && propuesta && (
        <Confirmacion titulo={`Emitir ${facturas(seEmiten.length)}`} textoAceptar={`Emitir ${facturas(seEmiten.length)}`} onAceptar={emitir} onCancelar={() => setConfirmando(false)}>
          <p>Con fecha {fecha(propuesta.fechaEmision)}, por {eur(importe)} en total. Se numeran en el orden de la lista.</p>
          <p>Una factura emitida no se elimina: se anula o se rectifica.</p>
        </Confirmacion>
      )}
    </div>
  );
}

function FilaPropuesta({ f, marcada, abierta, onMarcar, onAbrir, onDejar }: { f: FacturaPropuesta; marcada: boolean; abierta: boolean; onMarcar: (si: boolean) => void; onAbrir: () => void; onDejar: (id: string) => void }) {
  const nombre = f.detalle ? `${f.clienteNombre}, ${f.detalle}` : f.clienteNombre;
  const vencimientos = f.factura?.vencimientos ?? [];
  const reciben = [...new Set(f.albaranes.flatMap((a) => a.entregadoA ?? []))];
  return (
    <Fragment>
      <tr className={marcada ? undefined : "fila-apagada"}>
        <td><input type="checkbox" disabled={f.peticion === null} checked={marcada} onChange={(e) => onMarcar(e.target.checked)} aria-label={`Emitir la de ${nombre}`} /></td>
        <td data-titulo="Cliente"><div>
          <strong>{f.clienteNombre}</strong>
          {f.detalle && <span className="dato-menor">{f.detalle}</span>}
          {reciben.length > 0 && !f.detalle?.startsWith("Entregado a ") && <span className="dato-menor">{reciben.length === 1 ? `Entregado a ${reciben[0]}` : `Entregado a ${reciben.length} clientes`}</span>}
          {f.impedimento && <span className="dato-menor impide">{f.impedimento}</span>}
          {f.avisos.map((a) => <span key={a} className="dato-menor mal">{a}</span>)}
        </div></td>
        <td data-titulo="Entregas de"><div>{periodoEnPalabras(f.periodoDesde, f.periodoHasta)}{!f.periodoTerminado && <span className="dato-menor mal">Sin terminar</span>}</div></td>
        <td data-titulo="Albaranes"><button type="button" className="enlace" aria-expanded={abierta} onClick={onAbrir}>{f.albaranes.length === 1 ? `Albarán ${f.albaranes[0].numeroCompleto}` : `${f.albaranes.length} albaranes`}</button></td>
        <td data-titulo="Base" className="num">{f.factura && eur(f.factura.base)}</td>
        <td data-titulo="Total" className="num"><div>{f.factura && <><strong>{eur(f.factura.total)}</strong><EnSuMoneda divisa={f.factura.divisa} importe={f.factura.totalDivisa} /></>}</div></td>
        <td data-titulo="Vence"><div>{vencimientos.length > 0 && fecha(vencimientos[0].fecha)}{vencimientos.length > 1 && ` y ${vencimientos.length - 1} más`}{f.factura?.formaPago && <span className="dato-menor">{f.factura.formaPago}</span>}</div></td>
      </tr>
      {abierta && (
        <tr className="fila-detalle">
          <td colSpan={7}>
            <table className="tabla-ficha" aria-label={`Albaranes de ${nombre}`}>
              <tbody>
                {f.albaranes.map((a) => (
                  <tr key={a.id}>
                    <td data-titulo="Albarán"><Enlace a={`/albaranes/${a.id}`} className="mono entero">{a.numeroCompleto}</Enlace>{a.parte && <span className="dato-menor">Parcial</span>}</td>
                    {reciben.length > 0 && <td data-titulo="Entregado a">{a.entregadoA ?? f.clienteNombre}</td>}
                    <td data-titulo="Fecha">{fecha(a.fecha)}</td>
                    <td data-titulo="Referencia">{a.referencia}</td>
                    <td data-titulo="Base" className="num">{eur(a.base)}</td>
                    <td className="num"><button type="button" className="btn small terciario" onClick={() => onDejar(a.id)} aria-label={`Excluir ${a.numeroCompleto}`}>Excluir</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </td>
        </tr>
      )}
    </Fragment>
  );
}

/** Por dónde va y, al terminar, qué facturas se han hecho y cuáles no. */
function Resultado({ emision, fechaEmision, onParar, onOtraVez }: { emision: Proceso<FacturaPropuesta, FacturaDeBloque>; fechaEmision: string; onParar: () => void; onOtraVez: () => void }) {
  const bien = emision.hechos.filter((h) => h.r.facturaId);
  const mal = emision.hechos.filter((h) => !h.r.facturaId);
  const total = bien.reduce((t, h) => t + (h.r.total ?? 0), 0);
  return (
    <AvanceBloque proceso={emision} onParar={onParar} onOtraVez={onOtraVez} textos={{
      haciendo: "Emitiendo las facturas", hecho: `${facturas(bien.length)} ${bien.length === 1 ? "emitida" : "emitidas"}`, cuenta: "Facturas emitidas", otraVez: "Preparar las pendientes",
      corte: "La última factura puede haberse emitido. Al preparar las pendientes no se duplica ninguna.", faltan: (n) => (n === 1 ? "queda 1 sin emitir" : `quedan ${n} sin emitir`),
    }}>
      {mal.length > 0 && (
        <section aria-label="Facturas no emitidas">
          <h2 className="seccion-ficha">{mal.length === 1 ? "1 no emitida" : `${mal.length} no emitidas`}</h2>
          <div className="tarjeta-lista tabla-desplazable">
            <table className="tabla-ficha">
              <thead><tr><th>Cliente</th><th>Albaranes</th><th>Motivo</th></tr></thead>
              <tbody>{mal.map(({ propuesta: p, r }) => (
                <tr key={p.clave}>
                  <td data-titulo="Cliente"><div><strong>{p.clienteNombre}</strong>{p.detalle && <span className="dato-menor">{p.detalle}</span>}</div></td>
                  <td data-titulo="Albaranes"><div>{p.albaranes.slice(0, 3).map((a, i) => <Fragment key={a.id}>{i > 0 && ", "}<Enlace a={`/albaranes/${a.id}`} className="mono entero">{a.numeroCompleto}</Enlace></Fragment>)}{p.albaranes.length > 3 && ` y ${p.albaranes.length - 3} más`}</div></td>
                  <td data-titulo="Motivo" className="mal">{r.error}</td>
                </tr>
              ))}</tbody>
            </table>
          </div>
        </section>
      )}
      {bien.length > 0 && (
        <section aria-label="Facturas emitidas">
          {emision.termina && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con las facturas emitidas">
              <strong>{eur(total)} · {fecha(fechaEmision)}</strong>
              <DocumentosJuntos clase="factura" documentos={bien.map((h) => ({ id: h.r.facturaId!, numeroCompleto: h.r.numeroCompleto ?? "", clienteNombre: h.propuesta.clienteNombre }))} />
            </div>
          )}
          <div className="tarjeta-lista tabla-desplazable">
            <table className="tabla-ficha" aria-label="Facturas emitidas">
              <thead><tr><th>Factura</th><th>Cliente</th><th className="num">Total</th></tr></thead>
              <tbody>{bien.map(({ propuesta: p, r }) => (
                <tr key={p.clave}>
                  <td data-titulo="Factura"><Enlace a={`/facturas/${r.facturaId}`} className="mono entero">{r.numeroCompleto}</Enlace></td>
                  <td data-titulo="Cliente"><div>{p.clienteNombre}{p.detalle && <span className="dato-menor">{p.detalle}</span>}{r.avisoRiesgo && <span className="dato-menor mal">{r.avisoRiesgo}</span>}</div></td>
                  <td data-titulo="Total" className="num"><strong>{eur(r.total)}</strong></td>
                </tr>
              ))}</tbody>
            </table>
          </div>
        </section>
      )}
    </AvanceBloque>
  );
}
