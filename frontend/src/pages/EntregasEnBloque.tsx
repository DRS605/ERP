import { Fragment, useEffect, useMemo, useState } from "react";
import { AvanceBloque } from "../components/AvanceBloque";
import { Confirmacion } from "../components/BajaTercero";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { EnSuMoneda } from "../components/CampoDivisa";
import { DocumentosJuntos } from "../components/DocumentosJuntos";
import { Enlace } from "../components/Enlace";
import { SelectorMaestro } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { rutaCartaDeAlbaranes } from "../lib/cartasPorte";
import { api } from "../lib/cliente";
import {
  cuerpoEntregas, DE_CADA_VEZ, filtrosEntregas, primeraEntrega, QUE_SE_ENTREGA, vaEnParte,
  type AlbaranDeBloque, type Cantidades, type EntregaPropuesta, type FiltrosEntregas, type LineaAEntregar, type PropuestaEntregas, type QueSeEntrega,
} from "../lib/entregasBloque";
import { cantidad, eur, fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { leerLista, leerMaestrosFiltro, SIN_MAESTROS_FILTRO, type MaestrosFiltro, type Opcion } from "../lib/maestrosFiltro";
import { idsDe } from "../lib/documentosPendientes";
import { useConsulta, useIr } from "../lib/ruta";
import { useTandas, type Proceso } from "../lib/tandas";

const albaranes = (n: number) => (n === 1 ? "1 albarán" : `${n} albaranes`);
const kilos = (entregas: EntregaPropuesta[]) => entregas.reduce((t, e) => t + (e.kilos ?? 0), 0);

/**
 * Entrega de una vez los pedidos pendientes. Reparte lo que hay en el almacén por orden de entrega y enseña los albaranes que saldrían, con lo que falta de cada
 * pedido; se hacen los marcados, cada uno por su cuenta.
 */
export function EntregasEnBloque() {
  const inicial = useConsulta();
  const [filtros, setFiltros] = useState<FiltrosEntregas>(filtrosEntregas);
  /** Los elegidos en otra pantalla. */
  const [solo, setSolo] = useState<string[]>(() => idsDe(inicial.get("pedidos")));
  const [cliente, setCliente] = useState("");
  const [mas, setMas] = useState(false);
  const [fuera, setFuera] = useState<string[]>([]);
  const [cantidades, setCantidades] = useState<Cantidades>({});
  const [maestros, setMaestros] = useState<MaestrosFiltro & { transportistas: Opcion[] }>({ ...SIN_MAESTROS_FILTRO, transportistas: [] });
  const [propuesta, setPropuesta] = useState<PropuestaEntregas | null>(null);
  const [calculando, setCalculando] = useState(true);
  const [error, setError] = useState("");
  const [sinMarcar, setSinMarcar] = useState<Set<string>>(new Set());
  const [abiertas, setAbiertas] = useState<Set<string>>(new Set());
  const [confirmando, setConfirmando] = useState(false);
  const [vez, setVez] = useState(0);
  const reparto = useTandas<EntregaPropuesta, AlbaranDeBloque>(DE_CADA_VEZ);

  useEffect(() => {
    void Promise.all([leerMaestrosFiltro(), leerLista<Opcion>("/transportistas")]).then(([m, transportistas]) => setMaestros({ ...m, transportistas }));
  }, []);

  const viendoResultado = reparto.proceso !== null;
  const cuerpo = useMemo(() => cuerpoEntregas(filtros, fuera, cantidades, solo), [filtros, fuera, cantidades, solo]);
  useEffect(() => {
    if (viendoResultado) return;
    let vigente = true;
    setCalculando(true);
    const espera = setTimeout(() => {
      api.post<PropuestaEntregas>("/albaranes-venta/entregas/propuesta", cuerpo)
        .then((p) => { if (vigente) { setPropuesta(p); setError(""); } })
        .catch((e: Error) => { if (vigente) { setPropuesta(null); setError(e.message); } })
        .finally(() => vigente && setCalculando(false));
    }, 250);
    return () => {
      vigente = false;
      clearTimeout(espera);
    };
  }, [cuerpo, viendoResultado, vez]);

  const poner = (cambio: Partial<FiltrosEntregas>) => setFiltros((f) => ({ ...f, ...cambio }));
  const entregas = useMemo(() => propuesta?.entregas ?? [], [propuesta]);
  const marcadas = useMemo(() => new Set(entregas.filter((e) => !sinMarcar.has(e.clave)).map((e) => e.clave)), [entregas, sinMarcar]);
  const seHacen = entregas.filter((e) => marcadas.has(e.clave));
  const noSeHacen = entregas.filter((e) => !marcadas.has(e.clave));
  const importe = seHacen.reduce((t, e) => t + e.base, 0);
  const marcar = (claves: string[], si: boolean) => setSinMarcar((antes) => marcarFilas(antes, claves, !si));
  const abrir = (clave: string) => setAbiertas((antes) => marcarFilas(antes, [clave], !antes.has(clave)));
  const dejarFuera = (pedidos: string[]) => setFuera((antes) => [...new Set([...antes, ...pedidos])]);
  const incluir = (pedido: string) => {
    setFuera((antes) => antes.filter((x) => x !== pedido));
    setCantidades((antes) => Object.fromEntries(Object.entries(antes).filter(([, c]) => c.pedidoId !== pedido)));
  };
  const conMas = [filtros.tipoCliente, filtros.zonaId, filtros.comercialId, filtros.transportistaId].filter(Boolean).length;
  const negativos = filtros.entregar === "Todo" && seHacen.some((e) => e.lineas.some((l) => l.hay !== null && l.hay < l.cantidad));

  function hacer() {
    setConfirmando(false);
    void reparto.empezar(seHacen, (tanda) => api.post<AlbaranDeBloque[]>("/albaranes-venta/entregas", tanda.map((e) => e.peticion)));
  }

  function otraVez() {
    reparto.olvidar();
    setSinMarcar(new Set());
    setCantidades({});
    setVez((v) => v + 1);
  }

  if (reparto.proceso) return <Resultado proceso={reparto.proceso} dia={propuesta?.fecha ?? filtros.fecha} onParar={reparto.parar} onOtraVez={otraVez} />;

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Entregar pedidos en bloque</h1>
        <div className="acciones-lista">
          <button type="button" className="btn" disabled={calculando || seHacen.length === 0} onClick={() => setConfirmando(true)}>{seHacen.length === 0 ? "Generar albaranes" : `Generar ${albaranes(seHacen.length)}`}</button>
        </div>
      </div>

      {solo.length > 0 && <p className="aviso" role="note">{solo.length === 1 ? "1 pedido seleccionado." : `${solo.length} pedidos seleccionados.`} <button type="button" className="enlace" onClick={() => setSolo([])}>Todos los pendientes</button></p>}
      <section className="tarjeta-lista tarjeta-seccion filtros-riesgo" aria-label="Líneas a entregar">
        <div className="rejilla-filtros">
          <div className="campo"><label htmlFor="eb_fecha">Fecha de los albaranes</label><input id="eb_fecha" type="date" value={filtros.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></div>
          <div className="campo"><label htmlFor="eb_hasta">Pedidos para entregar hasta</label><input id="eb_hasta" type="date" disabled={solo.length > 0} value={filtros.hasta || filtros.fecha} onChange={(e) => poner({ hasta: e.target.value === filtros.fecha ? "" : e.target.value })} /></div>
          <div className="campo">
            <label htmlFor="eb_cliente">Cliente</label>
            {filtros.clienteId
              ? <div className="elegido"><span>{cliente}</span> <button type="button" className="btn small terciario" onClick={() => poner({ clienteId: "" })}>Todos</button></div>
              : <BuscadorCliente id="eb_cliente" onElegir={(c) => { setCliente(c.nombre); poner({ clienteId: c.id }); }} />}
          </div>
          <div className="campo">
            <label htmlFor="eb_que">A entregar</label>
            <select id="eb_que" value={filtros.entregar} onChange={(e) => poner({ entregar: e.target.value as QueSeEntrega })}>{QUE_SE_ENTREGA.map((q) => <option key={q.valor} value={q.valor}>{q.nombre}</option>)}</select>
          </div>
          <div className="campo">
            <label htmlFor="eb_juntar">Sin preferencia</label>
            <select id="eb_juntar" value={filtros.juntar ? "si" : ""} onChange={(e) => poner({ juntar: e.target.value === "si" })}>
              <option value="">Un albarán por pedido</option>
              <option value="si">Un albarán con todo</option>
            </select>
          </div>
          {maestros.almacenes.length > 1 && <div className="campo"><label htmlFor="eb_almacen">Almacén de salida</label><SelectorMaestro id="eb_almacen" valor={filtros.almacenId} opciones={maestros.almacenes} onCambio={(v) => poner({ almacenId: v })} vacioTexto="Según pedido" /></div>}
          {mas && (
            <>
              <div className="campo"><label htmlFor="eb_zona">Zona de reparto</label><SelectorMaestro id="eb_zona" valor={filtros.zonaId} opciones={maestros.zonas} onCambio={(v) => poner({ zonaId: v })} vacioTexto="Todas" /></div>
              <div className="campo"><label htmlFor="eb_transportista">Transportista</label><SelectorMaestro id="eb_transportista" valor={filtros.transportistaId} opciones={maestros.transportistas} onCambio={(v) => poner({ transportistaId: v })} vacioTexto="Todos" /></div>
              <div className="campo"><label htmlFor="eb_comercial">Comercial</label><SelectorMaestro id="eb_comercial" valor={filtros.comercialId} opciones={maestros.comerciales} onCambio={(v) => poner({ comercialId: v })} vacioTexto="Todos" /></div>
              <div className="campo"><label htmlFor="eb_tipo">Tipo de cliente</label><SelectorMaestro id="eb_tipo" valor={filtros.tipoCliente} opciones={maestros.tipos} onCambio={(v) => poner({ tipoCliente: v })} vacioTexto="Todos" /></div>
            </>
          )}
        </div>
        <div className="opciones-riesgo">
          <button type="button" className="btn small terciario" aria-expanded={mas} onClick={() => setMas(!mas)}>{mas ? "Menos opciones" : conMas > 0 ? `Más opciones (${conMas})` : "Más opciones"}</button>
        </div>
      </section>

      {error && <p className="aviso error" role="alert">{error}</p>}
      {propuesta && propuesta.sinPreparar > 0 && <p className="aviso" role="note">{albaranes(propuesta.sinPreparar)} más sin preparar. Se preparan al terminar estos {entregas.length}.</p>}
      {propuesta === null && !error && <p className="muted" role="status">Calculando reparto…</p>}
      {propuesta && entregas.length === 0 && <p className="vacio-ficha">{calculando ? "Calculando reparto…" : propuesta.fuera.length > 0 ? "Ninguno de los pedidos seleccionados se puede entregar." : "No hay pedidos pendientes de entregar con estos filtros."}</p>}
      {propuesta && propuesta.masTarde > 0 && !calculando && (
        <p className="muted">{propuesta.masTarde === 1 ? "1 pedido posterior" : `${propuesta.masTarde} pedidos posteriores`} del {fecha(filtros.hasta || filtros.fecha)}.</p>
      )}

      {entregas.length > 0 && (
        <>
          <div className="resumen-bloque" role="status">
            {calculando ? <span>Calculando reparto…</span> : <span><strong>{seHacen.length} de {albaranes(entregas.length)}</strong> · {eur(importe)}{kilos(seHacen) > 0 && ` · ${cantidad(Math.round(kilos(seHacen)))} kg`}</span>}
            {!calculando && noSeHacen.length > 0 && (
              <span className="muted">
                {noSeHacen.length === 1 ? "Las existencias de los pedidos sin marcar se mantienen asignadas." : `Las existencias de los ${noSeHacen.length} sin marcar se mantienen asignadas.`}{" "}
                <button type="button" className="enlace" onClick={() => { dejarFuera(noSeHacen.flatMap((e) => e.pedidos.map((p) => p.id))); setSinMarcar(new Set()); }}>Repartir entre los demás</button>
              </span>
            )}
          </div>
          <div className={`tarjeta-lista tabla-desplazable${calculando ? " calculando" : ""}`}>
            <table className="tabla-ficha tabla-bloque" aria-label="Albaranes a generar">
              <thead>
                <tr>
                  <th><MarcaFilas claves={entregas.map((e) => e.clave)} elegidos={marcadas} onMarcar={marcar} etiqueta="Generar todos" /></th>
                  <th>Cliente</th><th>Pedidos</th><th>Para el</th><th>A entregar</th><th>Origen</th><th className="num">Kilos</th><th className="num">Base</th>
                </tr>
              </thead>
              <tbody>
                {entregas.map((e) => (
                  <FilaEntrega key={e.clave} e={e} marcada={marcadas.has(e.clave)} abierta={abiertas.has(e.clave)} todo={filtros.entregar === "Todo"} onMarcar={(si) => marcar([e.clave], si)} onAbrir={() => abrir(e.clave)}
                    onDejar={(id) => dejarFuera([id])} onCantidad={(l, n) => setCantidades((antes) => ({ ...antes, [l.lineaPedidoId]: { pedidoId: l.pedidoId, cantidad: n } }))} />
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}

      {propuesta && propuesta.fuera.length > 0 && (
        <section aria-label="Pedidos excluidos">
          <h2 className="seccion-ficha">{propuesta.fuera.length === 1 ? "1 pedido excluido" : `${propuesta.fuera.length} pedidos excluidos`}</h2>
          <div className="tarjeta-lista tabla-desplazable">
            <table className="tabla-ficha">
              <thead><tr><th>Pedido</th><th>Cliente</th><th>Fecha de entrega</th><th>Motivo</th><th aria-label="Acciones" /></tr></thead>
              <tbody>
                {propuesta.fuera.map((p) => (
                  <tr key={p.id}>
                    <td data-titulo="Pedido"><Enlace a={`/pedidos-venta/${p.id}`} className="mono entero">{p.numeroCompleto}</Enlace></td>
                    <td data-titulo="Cliente">{p.clienteNombre}</td>
                    <td data-titulo="Para el"><Dia dia={p.fechaEntrega} /></td>
                    <td data-titulo="Motivo">{p.motivo}</td>
                    <td className="num">{p.elegido && <button type="button" className="btn small terciario" onClick={() => incluir(p.id)}>Volver a incluir</button>}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </section>
      )}

      {confirmando && propuesta && (
        <Confirmacion titulo={`Generar ${albaranes(seHacen.length)}`} textoAceptar={`Generar ${albaranes(seHacen.length)}`} onAceptar={hacer} onCancelar={() => setConfirmando(false)}>
          <p>Fecha: {fecha(propuesta.fecha)}, por {eur(importe)} en total. Se generará la salida de almacén.</p>
          {negativos && <p className="mal">Cantidad superior a las existencias: el almacén quedará en negativo.</p>}
        </Confirmacion>
      )}
    </div>
  );
}

/** El día acordado, en rojo si ya ha pasado. */
function Dia({ dia }: { dia: string | null }) {
  return dia ? <span className={dia < hoyIso() ? "mal" : undefined}>{fecha(dia)}</span> : null;
}

function FilaEntrega({ e, marcada, abierta, todo, onMarcar, onAbrir, onDejar, onCantidad }: {
  e: EntregaPropuesta; marcada: boolean; abierta: boolean; todo: boolean; onMarcar: (si: boolean) => void; onAbrir: () => void; onDejar: (pedidoId: string) => void; onCantidad: (l: LineaAEntregar, n: number) => void;
}) {
  const quien = e.pedidos.length === 1 ? e.pedidos[0].numeroCompleto : `${e.clienteNombre}, ${e.pedidos.length} pedidos`;
  const parte = vaEnParte(e);
  return (
    <Fragment>
      <tr className={marcada ? undefined : "fila-apagada"}>
        <td><input type="checkbox" checked={marcada} onChange={(x) => onMarcar(x.target.checked)} aria-label={`Crear el de ${quien}`} /></td>
        <td data-titulo="Cliente"><div>
          <strong>{e.clienteNombre}</strong>
          {e.destino && <span className="dato-menor">{e.destino}</span>}
          {e.facturarANombre && <span className="dato-menor">Facturar a {e.facturarANombre}</span>}
          {e.avisos.map((a) => <span key={a} className="dato-menor mal">{a}</span>)}
        </div></td>
        <td data-titulo="Pedidos"><div><button type="button" className="enlace" aria-expanded={abierta} onClick={onAbrir}>{e.pedidos.length === 1 ? `Pedido ${e.pedidos[0].numeroCompleto}` : `${e.pedidos.length} pedidos`}</button>{e.pedidos.length === 1 && e.pedidos[0].referencia && <span className="dato-menor">Ref. cliente {e.pedidos[0].referencia}</span>}</div></td>
        <td data-titulo="Para el"><Dia dia={primeraEntrega(e)} /></td>
        <td data-titulo="A entregar"><span className={`pill ${parte ? "warn" : "ok"}`}>{parte ? "En parte" : "Todo"}</span></td>
        <td data-titulo="Origen"><div>{e.almacen}{e.transportista && <span className="dato-menor">{e.transportista}</span>}</div></td>
        <td data-titulo="Kilos" className="num"><div>{e.kilos !== null && cantidad(e.kilos)}{e.sinPeso && <span className="dato-menor">{e.kilos === null ? "Sin peso" : "Con líneas sin peso"}</span>}</div></td>
        <td data-titulo="Base" className="num"><div><strong>{eur(e.base)}</strong><EnSuMoneda divisa={e.divisa} importe={e.baseDivisa} /></div></td>
      </tr>
      {abierta && (
        <tr className="fila-detalle">
          <td colSpan={8}>
            {e.pedidos.map((p) => (
              <section key={p.id} className="pedido-de-entrega" aria-label={`Pedido ${p.numeroCompleto}`}>
                <h3>
                  <Enlace a={`/pedidos-venta/${p.id}`}>Pedido {p.numeroCompleto}</Enlace>
                  {p.referencia && <span className="dato">Ref. cliente {p.referencia}</span>}
                  <span className="dato">Del {fecha(p.fecha)}</span>
                  <button type="button" className="btn small terciario" onClick={() => onDejar(p.id)} aria-label={`Excluir ${p.numeroCompleto}`}>Excluir</button>
                </h3>
                <table className="tabla-ficha tabla-lineas tabla-entrega" aria-label={`Líneas del ${p.numeroCompleto}`}>
                  <thead><tr><th>Artículo</th><th className="num pendiente">Pendiente</th><th className="num hay">Existencias</th><th className="num entrega">A entregar</th><th className="num base">Base</th></tr></thead>
                  <tbody>
                    {e.lineas.filter((l) => l.pedidoId === p.id).map((l) => (
                      <tr key={l.lineaPedidoId}>
                        <td data-titulo="Artículo"><div>{l.descripcion}{l.codigo && <span className="dato-menor mono">{l.codigo}</span>}</div></td>
                        <td data-titulo="Pendiente" className="num">{cantidad(l.pendiente)}{l.unidad && ` ${l.unidad}`}</td>
                        <td data-titulo="Existencias" className="num">{l.hay !== null && <span className={l.hay < l.pendiente ? "mal" : undefined}>{cantidad(l.hay)}</span>}</td>
                        <td data-titulo="A entregar" className="num"><Cuanto l={l} maximo={todo ? l.pendiente : l.hay ?? l.pendiente} onCambio={(n) => onCantidad(l, n)} /></td>
                        <td data-titulo="Base" className="num">{eur(l.base)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </section>
            ))}
          </td>
        </tr>
      )}
    </Fragment>
  );
}

/** Lo que se entrega de una línea. Al salir del campo se vuelve a repartir lo que hay. */
function Cuanto({ l, maximo, onCambio }: { l: LineaAEntregar; maximo: number; onCambio: (n: number) => void }) {
  const [texto, setTexto] = useState<string | null>(null);
  useEffect(() => setTexto(null), [l]);
  function dejar() {
    if (texto === null) return;
    const n = Number(texto);
    if (texto.trim() === "" || Number.isNaN(n) || n < 0 || n === l.cantidad) setTexto(null);
    else onCambio(n);
  }
  return (
    <input type="number" step="any" min={0} max={maximo} className="num" aria-label={`Cantidad a entregar de ${l.descripcion}`} value={texto ?? String(l.cantidad)}
      onChange={(e) => setTexto(e.target.value)} onBlur={dejar} onKeyDown={(e) => e.key === "Enter" && e.currentTarget.blur()} />
  );
}

/** Por dónde va y, al terminar, qué albaranes se han hecho y cuáles no. */
function Resultado({ proceso, dia, onParar, onOtraVez }: { proceso: Proceso<EntregaPropuesta, AlbaranDeBloque>; dia: string; onParar: () => void; onOtraVez: () => void }) {
  const bien = proceso.hechos.filter((h) => h.r.albaranId);
  const mal = proceso.hechos.filter((h) => !h.r.albaranId);
  const total = bien.reduce((t, h) => t + (h.r.base ?? 0), 0);
  const ir = useIr();
  // Un vehículo es de un transportista: con varios, sale una carta de porte de cada uno.
  const porTransportista = [...new Set(bien.map((h) => h.propuesta.transportista))].map((t) => ({ nombre: t, ids: bien.filter((h) => h.propuesta.transportista === t).map((h) => h.r.albaranId!) }));
  const pedidos = (e: EntregaPropuesta) => e.pedidos.map((p, i) => <Fragment key={p.id}>{i > 0 && ", "}<Enlace a={`/pedidos-venta/${p.id}`} className="mono entero">{p.numeroCompleto}</Enlace></Fragment>);
  return (
    <AvanceBloque proceso={proceso} onParar={onParar} onOtraVez={onOtraVez} textos={{
      haciendo: "Generando albaranes", hecho: `${albaranes(bien.length)} ${bien.length === 1 ? "generado" : "generados"}`, cuenta: "Albaranes generados", otraVez: "Preparar los pendientes",
      corte: "El último albarán puede haberse generado. Al preparar los pendientes no se duplica ninguno.", faltan: (n) => (n === 1 ? "queda 1 pendiente" : `quedan ${n} pendientes`),
    }}>
      {mal.length > 0 && (
        <section aria-label="Albaranes no generados">
          <h2 className="seccion-ficha">{mal.length === 1 ? "1 no generado" : `${mal.length} no generados`}</h2>
          <div className="tarjeta-lista tabla-desplazable">
            <table className="tabla-ficha">
              <thead><tr><th>Cliente</th><th>Pedidos</th><th>Motivo</th></tr></thead>
              <tbody>{mal.map(({ propuesta: e, r }) => (
                <tr key={e.clave}><td data-titulo="Cliente"><strong>{e.clienteNombre}</strong></td><td data-titulo="Pedidos"><div>{pedidos(e)}</div></td><td data-titulo="Motivo" className="mal">{r.error}</td></tr>
              ))}</tbody>
            </table>
          </div>
        </section>
      )}
      {bien.length > 0 && (
        <section aria-label="Albaranes generados">
          {proceso.termina && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con los albaranes generados">
              <strong>{eur(total)} · {fecha(dia)}</strong>
              <DocumentosJuntos clase="albaran" documentos={bien.map((h) => ({ id: h.r.albaranId!, numeroCompleto: h.r.numeroCompleto ?? "", clienteNombre: h.propuesta.clienteNombre }))} />
              {ir && porTransportista.map((t) => (
                <button key={t.nombre ?? ""} type="button" className="btn small secondary" onClick={() => ir(rutaCartaDeAlbaranes(t.ids))}>
                  Carta de porte{porTransportista.length > 1 && ` de ${t.nombre ?? "las entregas sin transportista"} (${t.ids.length})`}
                </button>
              ))}
            </div>
          )}
          <div className="tarjeta-lista tabla-desplazable">
            <table className="tabla-ficha" aria-label="Albaranes generados">
              <thead><tr><th>Albarán</th><th>Cliente</th><th>Pedidos</th><th>Origen</th><th className="num">Base</th></tr></thead>
              <tbody>{bien.map(({ propuesta: e, r }) => (
                <tr key={e.clave}>
                  <td data-titulo="Albarán"><Enlace a={`/albaranes/${r.albaranId}`} className="mono entero">{r.numeroCompleto}</Enlace></td>
                  <td data-titulo="Cliente"><div>{e.clienteNombre}{e.destino && <span className="dato-menor">{e.destino}</span>}</div></td>
                  <td data-titulo="Pedidos"><div>{pedidos(e)}</div></td>
                  <td data-titulo="Origen">{e.almacen}</td>
                  <td data-titulo="Base" className="num"><strong>{eur(r.base)}</strong></td>
                </tr>
              ))}</tbody>
            </table>
          </div>
        </section>
      )}
    </AvanceBloque>
  );
}
