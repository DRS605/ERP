import { Fragment, useEffect, useMemo, useRef, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { PERMISO_FORZAR_RIESGO } from "../components/ControlRiesgo";
import { Enlace } from "../components/Enlace";
import { SelectorMaestro } from "../components/Ficha";
import { FacturasJuntas } from "../components/FacturasJuntas";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { leerAlmacenes } from "../lib/almacenes";
import { CABECERA_FORZAR_RIESGO } from "../lib/api";
import { api } from "../lib/cliente";
import {
  AGRUPACIONES_FACTURA, cuerpoPropuesta, DE_CADA_VEZ, filtrosFacturacion, marcadaDeEntrada, PERIODICIDADES_FACTURA, periodoEnPalabras,
  type AgrupacionFactura, type FacturaDeBloque, type FacturaPropuesta, type FiltrosFacturacion, type PeriodicidadFactura, type PropuestaFacturacion,
} from "../lib/facturacionBloque";
import { eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import type { Almacen } from "../lib/movimientosStock";
import { sesion } from "../lib/sesion";

interface Opcion { id: string; nombre: string; codigo?: string; activo?: boolean; activa?: boolean }
interface Maestros { zonas: Opcion[]; comerciales: Opcion[]; formas: Opcion[]; tipos: Opcion[]; almacenes: Almacen[]; series: { tipoDocumento: string; ejercicio: number; prefijo: string }[] }
const SIN_MAESTROS: Maestros = { zonas: [], comerciales: [], formas: [], tipos: [], almacenes: [], series: [] };

/** Una factura del bloque y cómo ha ido. */
interface Hecha { propuesta: FacturaPropuesta; r: FacturaDeBloque }
interface Emision { total: number; hechas: Hecha[]; termina: boolean; corte: string | null }

const facturas = (n: number) => (n === 1 ? "1 factura" : `${n} facturas`);
const lista = <T,>(l: T[] | undefined | null): T[] => (Array.isArray(l) ? l : []);

/**
 * Factura de una vez los albaranes pendientes, como pide la ficha de cada cliente. Enseña las facturas que saldrían, con sus albaranes, importes y avisos;
 * se emiten las marcadas, cada una por su cuenta.
 */
export function FacturacionEnBloque() {
  const [filtros, setFiltros] = useState<FiltrosFacturacion>(filtrosFacturacion);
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
  const [emision, setEmision] = useState<Emision | null>(null);
  const [vez, setVez] = useState(0);
  const parar = useRef(false);

  useEffect(() => {
    const leer = <T,>(ruta: string) => api.get<T[]>(ruta).then(lista).catch(() => [] as T[]);
    void Promise.all([leer<Opcion>("/zonas-reparto"), leer<Opcion>("/comerciales"), leer<Opcion>("/formas-pago?uso=cobros"), leer<Opcion & { ambito: string }>("/tipos-tercero"), leerAlmacenes(), leer<Maestros["series"][number]>("/series")])
      .then(([zonas, comerciales, formas, tipos, almacenes, series]) => setMaestros({
        zonas, comerciales, formas, almacenes: lista(almacenes), series, tipos: tipos.filter((t) => t.ambito !== "Proveedor").map((t) => ({ ...t, id: t.nombre, codigo: undefined })),
      }));
    parar.current = false;
    // Al salir de la pantalla no se empieza ninguna más.
    return () => { parar.current = true; };
  }, []);

  const emitiendo = !!emision && !emision.termina;
  const viendoResultado = emision !== null;
  const cuerpo = useMemo(() => cuerpoPropuesta(filtros, fuera), [filtros, fuera]);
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
  // Con facturas a medio emitir, el navegador pregunta antes de cerrar.
  useEffect(() => {
    if (!emitiendo) return;
    const avisar = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener("beforeunload", avisar);
    return () => window.removeEventListener("beforeunload", avisar);
  }, [emitiendo]);

  const poner = (cambio: Partial<FiltrosFacturacion>) => setFiltros((f) => ({ ...f, ...cambio }));
  const propuestas = useMemo(() => propuesta?.facturas ?? [], [propuesta]);
  const marcadas = useMemo(() => new Set(propuestas.filter((f) => f.peticion !== null && (elegidas[f.clave] ?? marcadaDeEntrada(f))).map((f) => f.clave)), [propuestas, elegidas]);
  const seEmiten = propuestas.filter((f) => marcadas.has(f.clave));
  const importe = seEmiten.reduce((t, f) => t + (f.factura?.total ?? 0), 0);
  const marcar = (claves: string[], si: boolean) => setElegidas((antes) => ({ ...antes, ...Object.fromEntries(claves.map((c) => [c, si])) }));
  const abrir = (clave: string) => setAbiertas((antes) => marcarFilas(antes, [clave], !antes.has(clave)));
  const porRiesgo = propuestas.filter((f) => f.codigoImpedimento === "riesgo.superado").length;
  const puedeForzar = sesion.tienePermiso(PERMISO_FORZAR_RIESGO);
  const deFactura = [...new Set(maestros.series.filter((s) => s.tipoDocumento === "Factura" && s.ejercicio === Number(filtros.fechaEmision.slice(0, 4))).map((s) => s.prefijo))];
  const conMas = [filtros.desde, filtros.tipoCliente, filtros.zonaId, filtros.comercialId, filtros.almacenId, filtros.serie, filtros.formaPagoId].filter(Boolean).length;
  const enCurso = propuestas.filter((f) => f.peticion !== null && !f.periodoTerminado).length;

  async function emitir() {
    setConfirmando(false);
    const pedidas = [...seEmiten];
    const hechas: Hecha[] = [];
    parar.current = false;
    let corte: string | null = null;
    setEmision({ total: pedidas.length, hechas: [], termina: false, corte });
    for (let i = 0; i < pedidas.length && !parar.current && corte === null; i += DE_CADA_VEZ) {
      const tanda = pedidas.slice(i, i + DE_CADA_VEZ);
      await api.post<FacturaDeBloque[]>("/albaranes-venta/facturacion", tanda.map((f) => f.peticion), forzar ? { ...CABECERA_FORZAR_RIESGO } : undefined)
        .then((r) => { r.forEach((x, n) => hechas.push({ propuesta: tanda[n], r: x })); })
        .catch((e: unknown) => { corte = e instanceof Error ? e.message : "Se ha cortado la conexión."; });
      setEmision({ total: pedidas.length, hechas: [...hechas], termina: false, corte });
    }
    setEmision({ total: pedidas.length, hechas: [...hechas], termina: true, corte });
  }

  function otraVez() {
    setEmision(null);
    setElegidas({});
    setVez((v) => v + 1);
  }

  if (emision) return <Resultado emision={emision} fechaEmision={propuesta?.fechaEmision ?? filtros.fechaEmision} onParar={() => { parar.current = true; }} onOtraVez={otraVez} />;

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Facturar en bloque</h1>
        <div className="acciones-lista">
          <button type="button" className="btn" disabled={calculando || seEmiten.length === 0} onClick={() => setConfirmando(true)}>{seEmiten.length === 0 ? "Emitir facturas" : `Emitir ${facturas(seEmiten.length)}`}</button>
        </div>
      </div>

      <section className="tarjeta-lista tarjeta-seccion filtros-riesgo" aria-label="Qué se factura">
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
            <label htmlFor="fb_cada">Se les factura</label>
            <select id="fb_cada" value={filtros.periodicidad} onChange={(e) => poner({ periodicidad: e.target.value as "" | PeriodicidadFactura })}>
              <option value="">Con cualquier periodo</option>
              {PERIODICIDADES_FACTURA.map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="fb_como">Facturas de cada cliente</label>
            <select id="fb_como" value={filtros.agrupacion} onChange={(e) => poner({ agrupacion: e.target.value as "" | AgrupacionFactura })}>
              <option value="">Como dice su ficha</option>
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
              {deFactura.length > 1 && (
                <div className="campo">
                  <label htmlFor="fb_serie">Serie</label>
                  <select id="fb_serie" value={filtros.serie} onChange={(e) => poner({ serie: e.target.value })}><option value="">La de cada cliente</option>{deFactura.map((s) => <option key={s} value={s}>{s}</option>)}</select>
                </div>
              )}
              <div className="campo"><label htmlFor="fb_forma">Forma de pago</label><SelectorMaestro id="fb_forma" valor={filtros.formaPagoId} opciones={maestros.formas} onCambio={(v) => poner({ formaPagoId: v })} vacioTexto="La de cada cliente" /></div>
            </>
          )}
        </div>
        <div className="opciones-riesgo">
          {(porRiesgo > 0 || forzar) && puedeForzar && <label className="casilla"><input type="checkbox" checked={forzar} onChange={(e) => setForzar(e.target.checked)} />Facturar también a quien supera su límite de riesgo</label>}
          <button type="button" className="btn small terciario" aria-expanded={mas} onClick={() => setMas(!mas)}>{mas ? "Menos opciones" : conMas > 0 ? `Más opciones (${conMas})` : "Más opciones"}</button>
        </div>
      </section>

      {error && <p className="aviso error" role="alert">{error}</p>}
      {propuesta?.avisos.map((a) => <p key={a} className="aviso" role="note">{a}</p>)}
      {propuesta && propuesta.sinPreparar > 0 && <p className="aviso" role="note">Hay {facturas(propuesta.sinPreparar)} más. Se preparan cuando estén emitidas estas {propuestas.length}.</p>}
      {propuesta === null && !error && <p className="muted" role="status">Calculando las facturas…</p>}
      {propuesta && propuestas.length === 0 && <p className="vacio-ficha">{calculando ? "Calculando las facturas…" : "No hay albaranes por facturar con estos datos."}</p>}

      {propuestas.length > 0 && (
        <>
          <div className="resumen-bloque" role="status">
            {calculando ? <span>Calculando las facturas…</span> : <span><strong>{seEmiten.length} de {facturas(propuestas.length)}</strong> · {eur(importe)}</span>}
            {!calculando && enCurso > 0 && <span className="muted">{enCurso === 1 ? "A una le pueden faltar entregas: su periodo no ha terminado. Márcala si quieres emitirla ya." : `A ${enCurso} les pueden faltar entregas: su periodo no ha terminado. Márcalas si quieres emitirlas ya.`}</span>}
          </div>
          <div className={`tarjeta-lista tabla-desplazable${calculando ? " calculando" : ""}`}>
            <table className="tabla-ficha tabla-bloque" aria-label="Facturas que saldrán">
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
        <section aria-label="Albaranes que no entran">
          <h2 className="seccion-ficha">{propuesta.fuera.length === 1 ? "Se queda fuera un albarán" : `Se quedan fuera ${propuesta.fuera.length} albaranes`}</h2>
          <div className="tarjeta-lista tabla-desplazable">
            <table className="tabla-ficha">
              <thead><tr><th>Albarán</th><th>Fecha</th><th>Cliente</th><th>Motivo</th><th aria-label="Qué hacer" /></tr></thead>
              <tbody>
                {propuesta.fuera.map((a) => (
                  <tr key={a.id}>
                    <td data-titulo="Albarán"><Enlace a={`/albaranes/${a.id}`} className="mono entero">{a.numeroCompleto}</Enlace></td>
                    <td data-titulo="Fecha">{fecha(a.fecha)}</td>
                    <td data-titulo="Cliente">{a.clienteNombre}</td>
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
        <Confirmacion titulo={`Emitir ${facturas(seEmiten.length)}`} textoAceptar={`Emitir ${facturas(seEmiten.length)}`} onAceptar={() => void emitir()} onCancelar={() => setConfirmando(false)}>
          <p>Con fecha {fecha(propuesta.fechaEmision)}, por {eur(importe)} en total. Se numeran en el orden de la lista.</p>
          <p>Una factura emitida no se borra: si algo está mal, se anula o se rectifica.</p>
        </Confirmacion>
      )}
    </div>
  );
}

function FilaPropuesta({ f, marcada, abierta, onMarcar, onAbrir, onDejar }: { f: FacturaPropuesta; marcada: boolean; abierta: boolean; onMarcar: (si: boolean) => void; onAbrir: () => void; onDejar: (id: string) => void }) {
  const nombre = f.detalle ? `${f.clienteNombre}, ${f.detalle}` : f.clienteNombre;
  const vencimientos = f.factura?.vencimientos ?? [];
  return (
    <Fragment>
      <tr className={marcada ? undefined : "fila-apagada"}>
        <td><input type="checkbox" disabled={f.peticion === null} checked={marcada} onChange={(e) => onMarcar(e.target.checked)} aria-label={`Emitir la de ${nombre}`} /></td>
        <td data-titulo="Cliente"><div>
          <strong>{f.clienteNombre}</strong>
          {f.detalle && <span className="dato-menor">{f.detalle}</span>}
          {f.impedimento && <span className="dato-menor impide">{f.impedimento}</span>}
          {f.avisos.map((a) => <span key={a} className="dato-menor mal">{a}</span>)}
        </div></td>
        <td data-titulo="Entregas de"><div>{periodoEnPalabras(f.periodoDesde, f.periodoHasta)}{!f.periodoTerminado && <span className="dato-menor mal">Sin terminar</span>}</div></td>
        <td data-titulo="Albaranes"><button type="button" className="enlace" aria-expanded={abierta} onClick={onAbrir}>{f.albaranes.length === 1 ? `Albarán ${f.albaranes[0].numeroCompleto}` : `${f.albaranes.length} albaranes`}</button></td>
        <td data-titulo="Base" className="num">{f.factura && eur(f.factura.base)}</td>
        <td data-titulo="Total" className="num">{f.factura && <strong>{eur(f.factura.total)}</strong>}</td>
        <td data-titulo="Vence"><div>{vencimientos.length > 0 && fecha(vencimientos[0].fecha)}{vencimientos.length > 1 && ` y ${vencimientos.length - 1} más`}{f.factura?.formaPago && <span className="dato-menor">{f.factura.formaPago}</span>}</div></td>
      </tr>
      {abierta && (
        <tr className="fila-detalle">
          <td colSpan={7}>
            <table className="tabla-ficha" aria-label={`Albaranes de ${nombre}`}>
              <tbody>
                {f.albaranes.map((a) => (
                  <tr key={a.id}>
                    <td data-titulo="Albarán"><Enlace a={`/albaranes/${a.id}`} className="mono entero">{a.numeroCompleto}</Enlace>{a.parte && <span className="dato-menor">Solo una parte</span>}</td>
                    <td data-titulo="Fecha">{fecha(a.fecha)}</td>
                    <td data-titulo="Referencia">{a.referencia}</td>
                    <td data-titulo="Base" className="num">{eur(a.base)}</td>
                    <td className="num"><button type="button" className="btn small terciario" onClick={() => onDejar(a.id)} aria-label={`Dejar fuera ${a.numeroCompleto}`}>Dejar fuera</button></td>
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
function Resultado({ emision, fechaEmision, onParar, onOtraVez }: { emision: Emision; fechaEmision: string; onParar: () => void; onOtraVez: () => void }) {
  const [parando, setParando] = useState(false);
  const bien = emision.hechas.filter((h) => h.r.facturaId);
  const mal = emision.hechas.filter((h) => !h.r.facturaId);
  const sinHacer = emision.total - emision.hechas.length;
  const total = bien.reduce((t, h) => t + (h.r.total ?? 0), 0);
  return (
    <div>
      <div className="cabecera-lista">
        <h1>{emision.termina ? `${facturas(bien.length)} ${bien.length === 1 ? "emitida" : "emitidas"}` : "Emitiendo las facturas"}</h1>
        <div className="acciones-lista">
          {emision.termina
            ? <button type="button" className="btn" onClick={onOtraVez}>Preparar las que falten</button>
            : <button type="button" className="btn secondary" disabled={parando} onClick={() => { setParando(true); onParar(); }}>{parando ? "Parando…" : "Parar"}</button>}
        </div>
      </div>
      {!emision.termina && (
        <div className="avance" role="status">
          <progress max={emision.total} value={emision.hechas.length} aria-label="Facturas emitidas" />
          <span>{emision.hechas.length} de {emision.total}</span>
        </div>
      )}
      {emision.corte && <p className="aviso error" role="alert">Se ha cortado: {emision.corte} Puede que alguna de las últimas sí se haya emitido. Al preparar las que faltan no se repite ninguna.</p>}
      {emision.termina && !emision.corte && sinHacer > 0 && <p className="aviso" role="note">Has parado antes de terminar: {sinHacer === 1 ? "queda 1 sin emitir" : `quedan ${sinHacer} sin emitir`}.</p>}
      {mal.length > 0 && (
        <section aria-label="Las que no se han emitido">
          <h2 className="seccion-ficha">{mal.length === 1 ? "Una no se ha emitido" : `${mal.length} no se han emitido`}</h2>
          <div className="tarjeta-lista tabla-desplazable">
            <table className="tabla-ficha">
              <thead><tr><th>Cliente</th><th>Albaranes</th><th>Por qué</th></tr></thead>
              <tbody>{mal.map(({ propuesta: p, r }) => (
                <tr key={p.clave}>
                  <td data-titulo="Cliente"><div><strong>{p.clienteNombre}</strong>{p.detalle && <span className="dato-menor">{p.detalle}</span>}</div></td>
                  <td data-titulo="Albaranes"><div>{p.albaranes.slice(0, 3).map((a, i) => <Fragment key={a.id}>{i > 0 && ", "}<Enlace a={`/albaranes/${a.id}`} className="mono entero">{a.numeroCompleto}</Enlace></Fragment>)}{p.albaranes.length > 3 && ` y ${p.albaranes.length - 3} más`}</div></td>
                  <td data-titulo="Por qué" className="mal">{r.error}</td>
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
              <FacturasJuntas facturas={bien.map((h) => ({ id: h.r.facturaId!, numeroCompleto: h.r.numeroCompleto ?? "", clienteNombre: h.propuesta.clienteNombre }))} />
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
    </div>
  );
}
