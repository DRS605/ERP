import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { AnadirARecuento, type Aparecido } from "../components/AnadirARecuento";
import { Confirmacion } from "../components/BajaTercero";
import { Ficha } from "../components/Ficha";
import { LectorCodigos } from "../components/LectorCodigos";
import { Modal } from "../components/Modal";
import { api } from "../lib/cliente";
import type { ArticuloLeido } from "../lib/codigosBarras";
import { cantidad, eur, fecha, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import {
  conSigno, contado, diferencia, escrito, estadoRecuento, lineaLeida, lineasVistas, porGuardar, SIN_UBICACION, sitioDe,
  type Apunte, type Apuntes, type FiltroLineas, type LineaRecuento, type Recuento, type Ver,
} from "../lib/recuentos";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";

interface Props {
  id: string;
  onCerrar: () => void;
  /** Ha cambiado: la lista se refresca. */
  onCambio: () => void;
}

/** Con miles de líneas, escribir iría a tirones si se dibujaran todas. */
const DE_UNA_VEZ = 200;
const VER: { valor: Ver; nombre: string }[] = [{ valor: "todo", nombre: "Todo" }, { valor: "faltan", nombre: "Sin contar" }, { valor: "contado", nombre: "Contado" }, { valor: "difieren", nombre: "Lo que no cuadra" }];

/** Un recuento: se cuenta, se revisa lo que no cuadra y se regulariza. */
export function FichaRecuento({ id, onCerrar, onCambio }: Props) {
  const toast = useToast();
  const ir = useIr();
  const [recuento, setRecuento] = useState<Recuento | null>(null);
  const [error, setError] = useState("");
  const [apuntes, setApuntes] = useState<Apuntes>({});
  const [dialogo, setDialogo] = useState<"regularizar" | "anular" | "hoja" | Aparecido | null>(null);
  const [otraVez, setOtraVez] = useState<string[]>([]);
  const [aCero, setACero] = useState(false);
  const puede = sesion.tienePermiso("inventario.gestionar");

  useEffect(() => {
    let vigente = true;
    api.get<Recuento>(`/inventario/recuentos/${id}`).then((r) => vigente && setRecuento(r)).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [id]);
  const lineas = useMemo(() => recuento?.detalle ?? [], [recuento]);
  const pendientes = useMemo(() => porGuardar(lineas, apuntes), [lineas, apuntes]);

  const apuntar = useCallback((linea: string, cambio: Apunte) => setApuntes((a) => ({ ...a, [linea]: { ...a[linea], ...cambio } })), []);

  if (!recuento) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Recuento" pestanas={[{ id: "contar", titulo: "Recuento", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }

  const r = recuento;
  const estado = estadoRecuento(r.estado);
  const contando = puede && r.estado === "Abierto";
  const revisando = puede && r.estado === "Contado";
  const ruta = `/inventario/recuentos/${r.id}`;
  const archivo = r.numero.replace("/", "-");

  function queda(nuevo: Recuento, mensaje?: string) {
    setRecuento(nuevo);
    if (mensaje) toast(mensaje, "ok");
    onCambio();
  }
  async function guardar(): Promise<Recuento> {
    if (pendientes.length === 0) return r;
    const mal = pendientes.find((p) => p.cantidad !== null && !(p.cantidad >= 0));
    if (mal) throw new Error(`Lo contado de ${mal.codigo} no puede ser menos que cero.`);
    const enviado = apuntes;
    const nuevo = await api.put<Recuento>(`${ruta}/conteo`, { lineas: pendientes.map(({ lineaId, cantidad: n, observaciones }) => ({ lineaId, cantidad: n, observaciones })) });
    // Lo que se haya escrito mientras se guardaba sigue pendiente.
    setApuntes((ahora) => Object.fromEntries(Object.entries(ahora).filter(([linea, a]) => a !== enviado[linea])));
    queda(nuevo);
    return nuevo;
  }
  async function paso(que: "contado" | "reabrir" | "aplicar" | "anular", mensaje: string, cuerpo?: object) {
    queda(await api.post<Recuento>(`${ruta}/${que}`, cuerpo), mensaje);
    setDialogo(null);
    setOtraVez([]);
  }
  async function terminar() {
    await guardar();
    await paso("contado", "Recuento terminado: revisa lo que no cuadra.");
  }
  // Lo contado no se pierde por cerrar sin guardar.
  function cerrar() {
    if (!contando || pendientes.length === 0) return onCerrar();
    guardar().then(() => { toast("Conteo guardado.", "ok"); onCerrar(); }).catch((e: Error) => toast(e.message, "err"));
  }
  const descargar = (nombre: string, comoSeLlama: string) => descargarListado(`${ruta}/${nombre}`, comoSeLlama).catch((e: Error) => toast(e.message, "err"));
  const enlace = (texto: ReactNode, adonde: string) => (ir ? <button type="button" className="enlace" onClick={() => ir(adonde)}>{texto}</button> : <>{texto}</>);

  const difieren = lineas.filter((l) => l.contada && l.diferencia !== 0);
  const sinContar = lineas.filter((l) => !l.contada);
  const perdido = sinContar.filter((l) => (l.stockTeorico ?? 0) !== 0);

  const contar = <Contar recuento={r} lineas={lineas} apuntes={apuntes} editable={contando} onApuntar={apuntar} onAparece={setDialogo} pendientes={pendientes.length} enlace={enlace}
    onQuitar={(l) => void api.del<Recuento>(`${ruta}/lineas/${l.id}`).then((n) => queda(n, "Línea quitada.")).catch((e: Error) => toast(e.message, "err"))} />;
  const diferencias = r.sinVerTeorico ? <p className="vacio-ficha">Se cuenta a ciegas: lo que no cuadra sale al terminar de contar.</p> : (
    <>
      <dl className="datos-lote sin-raya">
        <div><dt>No cuadran</dt><dd>{r.conDiferencia} de {r.contadas} {r.contadas === 1 ? "contada" : "contadas"}{r.contadas < r.lineas && `, faltan ${r.lineas - r.contadas} por contar`}</dd></div>
        <div><dt>Falta por valor de</dt><dd className={r.falta > 0 ? "neg" : undefined}>{eur(r.falta)}</dd></div>
        <div><dt>Sobra por valor de</dt><dd>{eur(r.sobra)}</dd></div>
        <div><dt>En total</dt><dd className={r.sobra < r.falta ? "neg" : undefined}>{eur(Math.round((r.sobra - r.falta) * 100) / 100)}</dd></div>
      </dl>
      <div className="acciones-lista separadas">
        <button type="button" className="btn small secondary" onClick={() => void descargar("diferencias.pdf", `diferencias-${archivo}.pdf`)}>Imprimir diferencias</button>
        {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" onClick={() => void descargar("lineas.csv", `recuento-${archivo}.csv`)}>Hoja de cálculo</button>}
        {revisando && otraVez.length > 0 && <button type="button" className="btn small" onClick={() => void paso("reabrir", `${otraVez.length === 1 ? "Una línea" : `${otraVez.length} líneas`} por contar otra vez.`, { lineas: otraVez }).catch((e: Error) => toast(e.message, "err"))}>Contar otra vez {otraVez.length === 1 ? "la marcada" : `las ${otraVez.length} marcadas`}</button>}
      </div>
      {difieren.length === 0 ? <p className="vacio-ficha">{r.contadas === 0 ? "Todavía no se ha contado nada." : "Todo lo contado cuadra."}</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Lo que no cuadra">
            <thead>
              <tr>
                {revisando && <th>Otra vez</th>}
                <th>Artículo</th><th>Dónde</th><th className="num">Según el programa</th><th className="num">Contado</th><th className="num">Diferencia</th><th className="num">Valor</th><th>Quién lo contó</th>
              </tr>
            </thead>
            <tbody>
              {difieren.map((l) => (
                <tr key={l.id}>
                  {revisando && (
                    <td data-titulo="Contar otra vez"><input type="checkbox" aria-label={`Contar otra vez ${l.articulo}${sitioDe(l) && `, ${sitioDe(l)}`}`} checked={otraVez.includes(l.id)}
                      onChange={(e) => setOtraVez((v) => (e.target.checked ? [...v, l.id] : v.filter((x) => x !== l.id)))} /></td>
                  )}
                  <td data-titulo="Artículo">{enlace(l.articulo, `/productos/${l.productoId}?pestana=existencias`)}<span className="dato-menor">{[l.codigo, l.anadida && "apareció al contar", l.observaciones].filter(Boolean).join(" · ")}</span></td>
                  <td data-titulo="Dónde">{sitioDe(l)}</td>
                  <td data-titulo="Según el programa" className="num">{cantidadCon(l.stockTeorico ?? 0, l.unidad)}</td>
                  <td data-titulo="Contado" className="num">{cantidadCon(l.cantidadContada ?? 0, l.unidad)}{l.conteoAnterior !== null && <span className="dato-menor">antes {cantidad(l.conteoAnterior)}</span>}</td>
                  <td data-titulo="Diferencia" className={l.diferencia < 0 ? "num neg" : "num"}>{conSigno(l.diferencia, l.unidad)}</td>
                  <td data-titulo="Valor" className="num">{l.importe !== null && eur(l.importe)}</td>
                  <td data-titulo="Quién lo contó">{l.contadoPorNombre}{l.contadoEn && <span className="dato-menor entero">{fechaHora(l.contadoEn)}</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </>
  );
  const datos: [string, ReactNode][] = [
    ["Almacén", enlace(r.almacenNombre, `/almacenes/${r.almacenId}`)], ["Existencias a", fecha(r.fecha)], ["Descripción", r.descripcion], ["Qué se cuenta", r.alcance ?? "Todo el almacén"],
    ["Cómo se cuenta", [r.ciego && "A ciegas", r.almacenEnMarcha && "Con el almacén trabajando"].filter(Boolean).join(" · ") || "Viendo lo que dice el programa"],
    ["Lo abrió", [r.creadoPorNombre, fechaHora(r.creadoEn)].filter(Boolean).join(", ")], ["Lo regularizó", r.aplicadoEn && [r.aplicadoPorNombre, fechaHora(r.aplicadoEn)].filter(Boolean).join(", ")],
    ["Regularización", r.regularizacionId && <>{enlace(r.regularizacionNumero ?? "Documento", `/documentos-almacen/${r.regularizacionId}`)}{r.regularizacionAnulada && " (anulada)"}</>],
    ["Lo que no se contó", r.estado === "Aplicado" && sinContar.length === 0 && r.sinContarACero && "Se dejó a cero"],
  ];

  return (
    <>
      <Ficha key={r.estado} titulo={`Recuento ${r.numero}`} soloLectura={!contando} sigueAbierta onCerrar={cerrar} textoGuardar="Guardar conteo" onGuardar={async () => { await guardar(); toast("Conteo guardado.", "ok"); }}
        inicial={r.estado === "Abierto" ? "contar" : "diferencias"}
        principal={contando ? { texto: "He terminado de contar", onHacer: terminar } : revisando ? { texto: "Regularizar", onHacer: () => { setACero(false); setDialogo("regularizar"); } } : undefined}
        subtitulo={<><span>{r.almacenNombre}</span>{r.alcance && <span>· {r.alcance}</span>}<span>· {fecha(r.fecha)}</span><span className={`pill ${estado.clase}`}>{estado.nombre}</span></>}
        acciones={
          <>
            {(contando || revisando) && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("anular")}>Anular</button>}
            {revisando && <button type="button" className="btn small terciario" onClick={() => void paso("reabrir", "Puedes seguir contando.").catch((e: Error) => toast(e.message, "err"))}>Seguir contando</button>}
            {r.estado !== "Anulado" && <button type="button" className="btn small secondary" onClick={() => setDialogo("hoja")}>Hoja para contar</button>}
          </>
        }
        pestanas={[
          { id: "contar", titulo: contando ? "Contar" : "Líneas", contenido: contar },
          { id: "diferencias", titulo: "Lo que no cuadra", contenido: diferencias },
          {
            id: "datos", titulo: "Datos",
            contenido: (
              <>
                {r.regularizacionAnulada && <p className="aviso" role="note">Su regularización está anulada: las existencias volvieron a como estaban antes de regularizar.</p>}
                <dl className="datos-lote sin-raya">{datos.filter(([, v]) => v).map(([t, v]) => <div key={t}><dt>{t}</dt><dd>{v}</dd></div>)}</dl>
              </>
            ),
          },
        ]} />
      {dialogo === "regularizar" && (
        <Confirmacion titulo="Regularizar las existencias" textoAceptar="Regularizar" onAceptar={() => paso("aplicar", "Existencias regularizadas.", { sinContarACero: aCero })} onCancelar={() => setDialogo(null)}>
          {r.conDiferencia === 0 ? "Todo lo contado cuadra." : `Se ${r.conDiferencia === 1 ? "corrige una línea" : `corrigen ${r.conDiferencia} líneas`}: faltan ${eur(r.falta)} y sobran ${eur(r.sobra)}.`}
          {" "}{r.almacenEnMarcha || r.fecha === hoyIso() ? "Se hace con fecha de hoy." : `Se hace con fecha del ${fecha(r.fecha)}.`} Lo que se ha movido después se conserva.
          {sinContar.length > 0 && (
            <>
              <br /><br />{sinContar.length === 1 ? "Hay una línea sin contar." : `Hay ${sinContar.length} líneas sin contar.`} {!aCero && "Se quedan como están."}
              {perdido.length > 0 && <label className="casilla"><input type="checkbox" checked={aCero} onChange={(e) => setACero(e.target.checked)} /> Lo que no se ha contado no está: dejarlo a cero</label>}
            </>
          )}
        </Confirmacion>
      )}
      {dialogo === "anular" && (
        <Confirmacion titulo={`Anular el recuento ${r.numero}`} textoAceptar="Anular el recuento" peligro onAceptar={() => paso("anular", "Recuento anulado.")} onCancelar={() => setDialogo(null)}>
          Las existencias no cambian y lo contado deja de valer.
        </Confirmacion>
      )}
      {dialogo === "hoja" && <HojaParaContar ciego={r.sinVerTeorico} aMedias={contando && r.contadas > 0} onCerrar={() => setDialogo(null)}
        onImprimir={(consulta) => { setDialogo(null); return descargar(`hoja.pdf${consulta}`, `hoja-${archivo}.pdf`); }} />}
      {dialogo && typeof dialogo === "object" && <AnadirARecuento recuento={r} desde={dialogo} onCerrar={() => setDialogo(null)} onAnadido={(n) => { setDialogo(null); queda(n, "Añadido al recuento."); }} />}
    </>
  );
}

function HojaParaContar({ ciego, aMedias, onImprimir, onCerrar }: { ciego: boolean; aMedias: boolean; onImprimir: (consulta: string) => Promise<void>; onCerrar: () => void }) {
  const [teorico, setTeorico] = useState(false);
  const [pendientes, setPendientes] = useState(aMedias);
  return (
    <Modal titulo="Hoja para contar" textoGuardar="Imprimir" onCerrar={onCerrar} onGuardar={() => onImprimir(`?${new URLSearchParams({ teorico: String(teorico), pendientes: String(pendientes) })}`)}>
      <p>Las líneas salen por el recorrido del almacén, con sitio para escribir lo contado.</p>
      <label className="casilla"><input type="checkbox" checked={pendientes} onChange={(e) => setPendientes(e.target.checked)} /> Solo lo que falta por contar</label>
      {!ciego && <label className="casilla"><input type="checkbox" checked={teorico} onChange={(e) => setTeorico(e.target.checked)} /> Con lo que dice el programa</label>}
    </Modal>
  );
}

interface PropsContar {
  recuento: Recuento;
  lineas: LineaRecuento[];
  apuntes: Apuntes;
  editable: boolean;
  /** Cuántas líneas hay escritas y sin guardar. */
  pendientes: number;
  onApuntar: (linea: string, cambio: Apunte) => void;
  onAparece: (que: Aparecido) => void;
  onQuitar: (l: LineaRecuento) => void;
  enlace: (texto: ReactNode, adonde: string) => ReactNode;
}

function Contar({ recuento: r, lineas, apuntes, editable, pendientes, onApuntar, onAparece, onQuitar, enlace }: PropsContar) {
  const [filtro, setFiltro] = useState<FiltroLineas>({ ver: "todo", ubicacion: "", texto: "" });
  const [cuantas, setCuantas] = useState(DE_UNA_VEZ);
  const tabla = useRef<HTMLTableElement>(null);
  const poner = (cambio: Partial<FiltroLineas>) => { setFiltro((f) => ({ ...f, ...cambio })); setCuantas(DE_UNA_VEZ); };
  const vistas = lineasVistas(lineas, filtro, apuntes);
  const ubicaciones = useMemo(() => [...new Set(lineas.map((l) => l.ubicacionCodigo ?? SIN_UBICACION))], [lineas]);
  const [conTeorico, conDonde] = [!r.sinVerTeorico, ubicaciones.some((u) => u !== SIN_UBICACION)];
  const conLote = lineas.some((l) => l.lote);

  /** Cada lectura suma a lo contado en la línea del artículo, en la ubicación en la que se está. */
  function leido(x: ArticuloLeido): string | undefined {
    const linea = lineaLeida(lineas, x.producto.id, x.lote, filtro.ubicacion);
    if (typeof linea === "string") return `${x.producto.nombre}: ${linea}`;
    if (!linea) {
      onAparece({ articulo: x.producto, cantidad: x.cantidad, lote: x.lote, caducidad: x.caducidad, ubicacion: filtro.ubicacion });
      return `${x.producto.nombre}${x.lote ? `, lote ${x.lote},` : ""} no está en la hoja${filtro.ubicacion && filtro.ubicacion !== SIN_UBICACION ? ` de ${filtro.ubicacion}` : ""}.`;
    }
    onApuntar(linea.id, { cantidad: String(Math.round(((contado(linea, apuntes[linea.id]) ?? 0) + x.cantidad) * 1000) / 1000) });
    return undefined;
  }
  // La etiqueta de una ubicación dice dónde se está.
  function sitioLeido(codigo: string): string | undefined {
    const u = ubicaciones.find((x) => x !== SIN_UBICACION && x.toLowerCase() === codigo.toLowerCase());
    if (!u) return undefined;
    poner({ ubicacion: u, texto: "" });
    return `Contando en ${u}.`;
  }
  // Intro baja a la línea siguiente: se cuenta sin soltar el teclado.
  function bajar(e: KeyboardEvent<HTMLInputElement>) {
    if (e.key !== "Enter") return;
    e.preventDefault();
    const campos = [...(tabla.current?.querySelectorAll<HTMLInputElement>("input[data-contado]") ?? [])];
    campos[campos.indexOf(e.currentTarget) + 1]?.focus();
  }

  return (
    <>
      {editable && (
        <div className="lector-recuento">
          <LectorCodigos textoBoton="Contar" onLeido={leido} propio={sitioLeido} etiqueta={conDonde ? "Código de artículo o de ubicación" : undefined} />
          <button type="button" className="btn small secondary" onClick={() => onAparece({ ubicacion: filtro.ubicacion })}>Añadir algo que ha aparecido</button>
        </div>
      )}
      <div className="acciones-lista filtros-lista filtros-recuento">
        <div className="segmentado" role="group" aria-label="Qué se ve">
          {VER.filter((v) => conTeorico || v.valor !== "difieren").map((v) => <button key={v.valor} type="button" className={filtro.ver === v.valor ? "activo" : ""} aria-pressed={filtro.ver === v.valor} onClick={() => poner({ ver: v.valor })}>{v.nombre}</button>)}
        </div>
        {conDonde && (
          <select aria-label="Ubicación" value={filtro.ubicacion} onChange={(e) => poner({ ubicacion: e.target.value })}>
            <option value="">Todas las ubicaciones</option>
            {ubicaciones.map((u) => <option key={u} value={u}>{u === SIN_UBICACION ? "Sin ubicación" : u}</option>)}
          </select>
        )}
        <input className="buscador" type="search" aria-label="Buscar en el recuento" placeholder="Buscar" value={filtro.texto} onChange={(e) => poner({ texto: e.target.value })} />
        <span className="cuantas" role="status">{r.contadas} de {r.lineas} contadas{pendientes > 0 && ` · ${pendientes} sin guardar`}</span>
      </div>
      {vistas.length === 0 ? <p className="vacio-ficha">{filtro.ver === "faltan" && !filtro.texto && !filtro.ubicacion ? "Ya está todo contado." : "Ninguna línea coincide."}</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-recuento" aria-label="Líneas del recuento" ref={tabla}>
            <thead>
              <tr>
                {conDonde && <th>Ubicación</th>}<th>Artículo</th>{conLote && <th>Lote</th>}
                {conTeorico && <th className="num">Según el programa</th>}<th className="num">Contado</th>{conTeorico && <th className="num">Diferencia</th>}<th>Observaciones</th>
              </tr>
            </thead>
            <tbody>
              {vistas.slice(0, cuantas).map((l) => {
                const a = apuntes[l.id];
                const dif = diferencia(l, a);
                const cual = `${l.articulo}${sitioDe(l) && `, ${sitioDe(l)}`}`;
                return (
                  <tr key={l.id}>
                    {conDonde && <td data-titulo="Ubicación" className="mono entero">{l.ubicacionCodigo}</td>}
                    <td data-titulo="Artículo">
                      {editable ? l.articulo : enlace(l.articulo, `/productos/${l.productoId}?pestana=existencias`)}
                      <span className="dato-menor">{l.codigo}{l.anadida && <> · apareció al contar{editable && <> <button type="button" className="enlace" aria-label={`Quitar ${cual}`} onClick={() => onQuitar(l)}>Quitar</button></>}</>}</span>
                    </td>
                    {conLote && <td data-titulo="Lote" className="mono">{l.lote}{l.caducidad && <span className="dato-menor entero">cad. {fecha(l.caducidad)}</span>}</td>}
                    {conTeorico && (
                      <td data-titulo="Según el programa" className="num">
                        {cantidadCon(l.stockTeorico ?? 0, l.unidad)}
                        {r.estado !== "Aplicado" && !r.almacenEnMarcha && l.stockActual !== null && l.stockActual !== l.stockTeorico && (
                          <span className="dato-menor" title="Se ha movido después de abrir el recuento: la diferencia se suma a lo que haya entonces">ahora {cantidad(l.stockActual)}</span>
                        )}
                      </td>
                    )}
                    <td data-titulo="Contado" className="num">
                      {editable
                        ? <input type="number" min="0" step="0.001" data-contado className="campo-contado" aria-label={`Contado ${cual}`} value={escrito(l, a)} onChange={(e) => onApuntar(l.id, { cantidad: e.target.value })} onKeyDown={bajar} />
                        : l.cantidadContada !== null && cantidadCon(l.cantidadContada, l.unidad)}
                      {l.conteoAnterior !== null && <span className="dato-menor">antes {cantidad(l.conteoAnterior)}</span>}
                    </td>
                    {conTeorico && <td data-titulo="Diferencia" className={dif !== null && dif < 0 ? "num neg" : "num"}>{dif === null ? "" : dif === 0 ? "Cuadra" : conSigno(dif, l.unidad)}</td>}
                    <td data-titulo="Observaciones">
                      {editable ? <input aria-label={`Observaciones ${cual}`} maxLength={200} value={a?.observaciones ?? l.observaciones ?? ""} onChange={(e) => onApuntar(l.id, { observaciones: e.target.value })} /> : l.observaciones}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      {vistas.length > cuantas && <button type="button" className="btn small secondary boton-seccion" onClick={() => setCuantas((n) => n + DE_UNA_VEZ)}>Ver más ({vistas.length - cuantas})</button>}
    </>
  );
}

