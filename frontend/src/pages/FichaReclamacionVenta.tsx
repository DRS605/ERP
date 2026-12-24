import { useEffect, useMemo, useState, type ReactNode } from "react";
import { AdjuntosReclamacion } from "../components/AdjuntosReclamacion";
import { useMaestrosVenta } from "../components/CabeceraVenta";
import { AbonarReclamacion, ReponerReclamacion } from "../components/CompensarReclamacion";
import { CampoNotas, CamposReclamacion } from "../components/DatosReclamacion";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento } from "../components/DocumentoLeido";
import { TotalDocumento } from "../components/EditorLineasVenta";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { EnviarDocumento } from "../components/EnviarDocumento";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { LineasReclamacion } from "../components/LineasReclamacion";
import { ResolverReclamacion } from "../components/ResolverReclamacion";
import { TrazaDocumento } from "../components/TrazaDocumento";
import { api } from "../lib/cliente";
import { documentoDe, useMotivosIncidencia, type FuenteDevolvible } from "../lib/devolucionesVenta";
import { cantidad, fecha, fechaHora } from "../lib/format";
import { EN_ESPANOL, nombreDeIdioma } from "../lib/idiomas";
import { descargarListado } from "../lib/listadoTerceros";
import { ContextoMoneda, dineroEn, monedaDe, textoMoneda } from "../lib/moneda";
import {
  cuerpoReclamacion, DOCUMENTOS_COMPENSACION, ESTADOS_RECLAMACION, faltaEnReclamacion, formularioDeReclamacion, nombreCanal, nombreCompensacion, pendientesDe, porUnidades, RESOLUCIONES, sinContestar, useOpcionesReclamacion,
  type FormularioReclamacion, type ReclamacionCompensada, type ReclamacionVenta,
} from "../lib/reclamacionesVenta";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

interface Props {
  id: string;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
}

/** Una reclamación: qué cuenta el cliente, lo que se va hablando, lo que se le contesta y con qué se le compensa. */
export function FichaReclamacionVenta({ id, onCerrar, onCambio }: Props) {
  const [reclamacion, setReclamacion] = useState<ReclamacionVenta | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    api.get<ReclamacionVenta>(`/reclamaciones-venta/${id}`).then((r) => vigente && setReclamacion(r)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [id]);
  if (!reclamacion) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Reclamación" pestanas={[{ id: "reclamacion", titulo: "Reclamación", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  return <Reclamacion reclamacion={reclamacion} onCerrar={onCerrar} onCambio={(r) => { setReclamacion(r); onCambio(); }} />;
}

type Dialogo = "contestar" | "abonar" | "reponer" | "cerrar" | "anular" | "enviar";

function Reclamacion({ reclamacion: r, onCerrar, onCambio }: { reclamacion: ReclamacionVenta; onCerrar: () => void; onCambio: (cambiada: ReclamacionVenta) => void }) {
  const toast = useToast();
  const ir = useIr();
  const puede = sesion.tienePermiso("factura.emitir");
  const edita = puede && r.estado !== "Anulada";
  const abierta = sinContestar(r);
  const [form, setForm] = useState<FormularioReclamacion>(() => formularioDeReclamacion(r));
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);
  const [motivos] = useMotivosIncidencia();
  const opciones = useOpcionesReclamacion();
  const maestros = useMaestrosVenta(edita);
  const poner = (cambio: Partial<FormularioReclamacion>) => setForm((f) => ({ ...f, ...cambio }));
  const cuerpoDe = (f: FormularioReclamacion) => JSON.stringify(cuerpoReclamacion(f, abierta));
  const cambiada = edita && cuerpoDe(form) !== cuerpoDe(formularioDeReclamacion(r));
  const fuentes = useMemo<FuenteDevolvible[]>(() => [...new Map(r.lineas.map((l): [string, FuenteDevolvible] => [documentoDe(l), { que: l.albaranId ? "albaranId" : "facturaId", id: documentoDe(l) }])).values()], [r.lineas]);

  /** Lo que se ha hecho aparte (un apunte, una foto) no pierde lo que se está escribiendo. */
  const alDia = (nueva: ReclamacionVenta) => {
    if (!cambiada) setForm(formularioDeReclamacion(nueva));
    onCambio(nueva);
  };
  const rehacer = (nueva: ReclamacionVenta) => {
    setForm(formularioDeReclamacion(nueva));
    onCambio(nueva);
    setDialogo(null);
  };
  async function guardar() {
    const falta = abierta ? faltaEnReclamacion(form) : null;
    if (falta) throw new ErrorFicha(falta, "reclamacion");
    rehacer(await api.put<ReclamacionVenta>(`/reclamaciones-venta/${r.id}`, cuerpoReclamacion(form, abierta)));
    toast("Reclamación guardada.", "ok");
  }
  /** Lo escrito se guarda antes de contestarla o compensarla. */
  const antes = (hacer: () => void) => async () => { if (cambiada) await guardar(); hacer(); };
  const hacer = (que: "estudiar" | "cerrar" | "reabrir" | "anular", mensaje: string) => async (motivo?: string) => {
    if (cambiada && que !== "anular") await guardar();
    rehacer(await api.post<ReclamacionVenta>(`/reclamaciones-venta/${r.id}/${que}`, motivo ? { motivo } : undefined));
    toast(mensaje, "ok");
  };
  const yaMismo = (que: "estudiar" | "reabrir", mensaje: string) => void hacer(que, mensaje)().catch((e: Error) => toast(e.message, "err"));
  const compensada = ({ reclamacion, hechas, error }: ReclamacionCompensada) => {
    rehacer(reclamacion);
    const numeros = hechas.map((c) => c.numero).join(", ");
    if (error) toast(`${numeros ? `Hecho en ${numeros}, pero falta parte: ` : ""}${error}`, "err");
    else toast(hechas[0]?.documento === "Reposicion" ? `Hecho el albarán ${numeros}.` : `Abonada en ${numeros}.`, "ok");
  };
  const imprimir = (mas = "") => descargarListado(`/reclamaciones-venta/${r.id}/pdf${mas}`, `Reclamacion-${r.numeroCompleto.replace(/\//g, "-")}.pdf`).catch((e: Error) => toast(e.message, "err"));

  // Lo que falta por hacer para compensarla; lo primero, el botón principal.
  const porHacer = [
    pendientesDe(r, "Abono").length > 0 && { texto: "Abonar", onHacer: antes(() => setDialogo("abonar")) },
    pendientesDe(r, "Reposicion").length > 0 && { texto: "Reponer", onHacer: antes(() => setDialogo("reponer")) },
    pendientesDe(r, "Devolucion").length > 0 && ir && { texto: "Hacer la devolución", onHacer: antes(() => ir(`/devoluciones/nuevo?reclamacion=${r.id}`)) },
  ].filter((x) => !!x);
  const reabrible = puede && (r.estado === "Cerrada" || r.estado === "Rechazada") && (r.compensaciones.length === 0 || !!r.motivoCierre);
  const estado = ESTADOS_RECLAMACION[r.estado];
  const datos: [string, ReactNode][] = [
    ["Cliente", r.clienteId ? <Enlace a={`/clientes/${r.clienteId}`}>{r.clienteNombre}</Enlace> : r.clienteNombre],
    ["Se factura a", r.facturarAId && <Enlace a={`/clientes/${r.facturarAId}`}>{r.facturarANombre}</Enlace>],
    ["Fecha", fecha(r.fecha)],
    [r.albaranes.length === 1 ? "Albarán" : "Albaranes", r.albaranes.length > 0 && <DocumentosEnlazados documentos={r.albaranes} base="/albaranes" />],
    [r.facturas.length === 1 ? "Factura" : "Facturas", r.facturas.length > 0 && <DocumentosEnlazados documentos={r.facturas} base="/facturas" />],
    ["Divisa", textoMoneda(r)],
    ...(edita && abierta ? [] : [["Por qué reclama", r.motivoNombre], ["Cómo llegó", nombreCanal(r.canal)]] as [string, ReactNode][]),
    ...(edita ? [] : [["Quién reclama", r.contacto], ["Su referencia", r.referencia], ["Quién la lleva", r.responsableNombre]] as [string, ReactNode][]),
  ];

  return (
    <ContextoMoneda.Provider value={monedaDe(r)}>
      <Ficha titulo={`Reclamación ${r.numeroCompleto}`} sigueAbierta soloLectura={!edita} onCerrar={onCerrar} onGuardar={guardar}
        principal={!edita ? undefined : abierta ? { texto: "Contestar", onHacer: antes(() => setDialogo("contestar")) } : porHacer[0]}
        subtitulo={<><span>{r.clienteNombre}</span><span>· {fecha(r.fecha)}</span><span className={`pill ${estado.clase}`}>{estado.nombre}</span>{r.vencida && <span className="pill err">Fuera de plazo</span>}</>}
        acciones={
          <>
            {edita && r.compensaciones.length === 0 && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("anular")}>Anular</button>}
            {edita && r.estado === "PorCompensar" && <button type="button" className="btn small terciario" onClick={() => setDialogo("cerrar")}>Cerrar sin compensar</button>}
            {reabrible && <button type="button" className="btn small terciario" onClick={() => yaMismo("reabrir", "Vuelve a estar abierta.")}>Volver a abrir</button>}
            {edita && r.estado === "Abierta" && <button type="button" className="btn small terciario" onClick={() => yaMismo("estudiar", "Queda en estudio.")}>Empezar a mirarla</button>}
            {edita && porHacer.slice(1).map((x) => <button key={x.texto} type="button" className="btn small terciario" onClick={() => void x.onHacer().catch((e: Error) => toast(e.message, "err"))}>{x.texto}</button>)}
            {puede && r.estado !== "Anulada" && <button type="button" className="btn small terciario" onClick={() => setDialogo("enviar")}>{r.resolucion ? "Enviar la respuesta" : "Enviar el acuse de recibo"}</button>}
            <button type="button" className="btn small terciario" onClick={() => void imprimir("?interna=true")}>Hoja interna</button>
            {nombreDeIdioma(r.idioma) && <button type="button" className="btn small terciario" onClick={() => void imprimir(EN_ESPANOL)}>Imprimir en español</button>}
            <button type="button" className="btn small secondary" onClick={() => void imprimir()}>Imprimir</button>
          </>
        }
        pestanas={[
          {
            id: "reclamacion", titulo: "Reclamación",
            contenido: (
              <>
                {r.estado === "Anulada" && <p className="aviso error" role="note">Anulada el {fechaHora(r.cerradaEn)}: {r.motivoCierre}.</p>}
                {r.estado === "Cerrada" && r.motivoCierre && <p className="aviso" role="note">Cerrada el {fechaHora(r.cerradaEn)} sin compensar lo que faltaba: {r.motivoCierre}.</p>}
                {r.vencida && <p className="aviso error" role="note">Había que contestarle antes del {fecha(r.contestarAntesDe)}.</p>}
                <DatosDocumento datos={datos} />
                {!(edita && abierta) && <><h3 className="seccion-ficha">Lo que cuenta</h3><p className="observaciones-documento">{r.descripcion}</p></>}
                {r.respuesta && r.resolucion && (
                  <>
                    <h3 className="seccion-ficha">Lo que se le contesta</h3>
                    <p className="nota-corregida"><strong>{RESOLUCIONES[r.resolucion]}</strong> el {fecha(r.fechaResolucion)}{r.resueltaPor && `, por ${r.resueltaPor}`}.</p>
                    <p className="observaciones-documento">{r.respuesta}</p>
                  </>
                )}
                {edita && !abierta && <h3 className="seccion-ficha">Quién reclama y quién la lleva</h3>}
                {edita && <CamposReclamacion form={form} poner={poner} motivos={motivos} opciones={opciones} de={r} contestada={!abierta} />}
                {edita && abierta ? (
                  <>
                    <h3 className="seccion-ficha">Qué reclama, si es por algo que se ha llevado</h3>
                    <LineasReclamacion fuentes={fuentes} clienteId={r.clienteId} form={form} poner={poner} motivos={motivos} deId={r.id} />
                  </>
                ) : r.lineas.length > 0 && <Reclamadas reclamacion={r} />}
                {r.compensaciones.length > 0 && <Compensaciones reclamacion={r} />}
              </>
            ),
          },
          { id: "seguimiento", titulo: "Seguimiento", contenido: <Seguimiento reclamacion={r} puede={puede} onCambio={alDia} /> },
          { id: "adjuntos", titulo: r.adjuntos.length > 0 ? `Fotos y documentos (${r.adjuntos.length})` : "Fotos y documentos", contenido: <AdjuntosReclamacion reclamacion={r} puede={edita} onCambio={alDia} /> },
          { id: "documentos", titulo: "Documentos relacionados", contenido: <TrazaDocumento tipo="Reclamacion" id={r.id} version={`${r.estado}${r.compensaciones.length}`} /> },
          { id: "notas", titulo: "Notas", contenido: edita ? <CampoNotas form={form} poner={poner} /> : r.notasInternas ? <p className="observaciones-documento">{r.notasInternas}</p> : <p className="vacio-ficha">Sin notas.</p> },
        ]} />
      {dialogo === "contestar" && <ResolverReclamacion reclamacion={r} motivos={motivos} onCerrar={() => setDialogo(null)} onHecho={(x) => { rehacer(x); toast(x.estado === "PorCompensar" ? "Contestada. Falta compensarle." : "Contestada.", "ok"); }} />}
      {dialogo === "abonar" && <AbonarReclamacion reclamacion={r} onCerrar={() => setDialogo(null)} onHecho={compensada} />}
      {dialogo === "reponer" && <ReponerReclamacion reclamacion={r} onCerrar={() => setDialogo(null)} onHecho={compensada} almacenes={maestros.almacenes} transportistas={maestros.transportistas} />}
      {dialogo === "cerrar" && (
        <DialogoMotivo titulo={`Cerrar ${r.numeroCompleto} sin compensar`} textoAceptar="Cerrar" onAceptar={hacer("cerrar", "Reclamación cerrada.")} onCancelar={() => setDialogo(null)}>
          Lo que falta de lo que se le reconoció no se le compensa. Se puede volver a abrir.
        </DialogoMotivo>
      )}
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular ${r.numeroCompleto}`} textoAceptar="Anular" onAceptar={hacer("anular", "Reclamación anulada.")} onCancelar={() => setDialogo(null)}>
          Es para la que se apuntó por error. Si el cliente no tiene razón, contéstasela. La reclamación conserva su número.
        </DialogoMotivo>
      )}
      {dialogo === "enviar" && (
        <EnviarDocumento que={`${r.resolucion ? "la respuesta a" : "el acuse de recibo de"} ${r.numeroCompleto}`} ruta={`/reclamaciones-venta/${r.id}`} idioma={r.idioma} onCerrar={() => setDialogo(null)}
          onEnviado={() => void api.get<ReclamacionVenta>(`/reclamaciones-venta/${r.id}`).then(alDia).catch(() => undefined)} />
      )}
    </ContextoMoneda.Provider>
  );
}

/** Lo que reclama y, si ya se le ha contestado, lo que se le reconoce de cada cosa. */
function Reclamadas({ reclamacion: r }: { reclamacion: ReclamacionVenta }) {
  const { dinero } = dineroEn(r.divisa);
  const contestada = r.lineas.some((l) => l.compensacion);
  return (
    <>
      <h3 className="seccion-ficha">Qué reclama{r.resolucion && r.resolucion !== "Rechazada" ? " y qué se le reconoce" : ""}</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-lineas" aria-label="Lo que reclama">
          <thead><tr><th>Artículo</th><th>Salió con</th><th className="num">Reclama</th><th className="num">Por importe de</th>{contestada && <><th>Cómo se le compensa</th><th className="num">Se le reconoce</th></>}</tr></thead>
          <tbody>
            {r.lineas.map((l) => (
              <tr key={l.id}>
                <td data-titulo="Artículo">
                  <div>
                    {l.productoId ? <Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace> : l.descripcion}
                    {(l.lote || l.motivoNombre || l.referenciaCliente) && (
                      <span className="dato-menor">{l.lote && <>Lote <span className="mono">{l.lote}</span>. </>}{l.motivoNombre && `${l.motivoNombre}. `}{l.referenciaCliente && `Su ref. ${l.referenciaCliente}`}</span>
                    )}
                  </div>
                </td>
                <td data-titulo="Salió con">{l.albaranId ? <Enlace a={`/albaranes/${l.albaranId}`} className="mono entero">{l.albaranNumero}</Enlace> : <Enlace a={`/facturas/${l.facturaId}`} className="mono entero">{l.facturaNumero}</Enlace>}</td>
                <td data-titulo="Reclama" className="num">{cantidad(l.cantidad)}{l.cantidad < l.vendida && ` de ${cantidad(l.vendida)}`}</td>
                <td data-titulo="Por importe de" className="num">{l.precioUnitario === null ? "" : dinero(l.importeReclamado)}</td>
                {contestada && (
                  <>
                    <td data-titulo="Cómo se le compensa">
                      <div>
                        {nombreCompensacion(l.compensacion)}
                        {(l.cantidadPendiente > 0 || l.importePendiente > 0) && r.estado === "PorCompensar" && <span className="dato-menor">Falta{porUnidades(l.compensacion) ? `${l.cantidadPendiente === 1 ? "" : "n"} ${cantidad(l.cantidadPendiente)}` : `n ${dinero(l.importePendiente)}`}</span>}
                      </div>
                    </td>
                    <td data-titulo="Se le reconoce" className="num">{porUnidades(l.compensacion) ? <div>{cantidad(l.cantidadReconocida)}{l.importeReconocido > 0 && <span className="dato-menor">{dinero(l.importeReconocido)}</span>}</div> : l.importeReconocido > 0 ? dinero(l.importeReconocido) : ""}</td>
                  </>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="totales-documento">
        <TotalDocumento etiqueta="Reclama, sin impuestos" valor={dinero(r.reclamado)} fuerte={!r.reconocido} />
        {r.reconocido > 0 && <TotalDocumento etiqueta="Se le reconoce" valor={dinero(r.reconocido)} fuerte={!r.porCompensar} />}
        {r.porCompensar > 0 && <TotalDocumento etiqueta="Por compensar" valor={dinero(r.porCompensar)} fuerte />}
      </div>
    </>
  );
}

function Compensaciones({ reclamacion: r }: { reclamacion: ReclamacionVenta }) {
  const { dinero } = dineroEn(r.divisa);
  return (
    <>
      <h3 className="seccion-ficha">Con qué se le ha compensado</h3>
      <table className="tabla-ficha tabla-compensaciones" aria-label="Con qué se le ha compensado">
        <thead><tr><th>Documento</th><th>Número</th><th>Fecha</th><th className="num">Sin impuestos</th></tr></thead>
        <tbody>
          {r.compensaciones.map((c) => (
            <tr key={`${c.documento}${c.id}`}>
              <td data-titulo="Documento">{DOCUMENTOS_COMPENSACION[c.documento].nombre}</td>
              <td data-titulo="Número"><Enlace a={`${DOCUMENTOS_COMPENSACION[c.documento].ruta}/${c.id}`} className="mono entero">{c.numero}</Enlace></td>
              <td data-titulo="Fecha">{fecha(c.fecha)}</td>
              <td data-titulo="Sin impuestos" className="num">{dinero(c.importe)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}

/** Lo que se ha hecho y lo que se ha hablado, lo último primero. */
function Seguimiento({ reclamacion: r, puede, onCambio }: { reclamacion: ReclamacionVenta; puede: boolean; onCambio: (r: ReclamacionVenta) => void }) {
  const [texto, setTexto] = useState("");
  const [error, setError] = useState("");
  const [apuntando, setApuntando] = useState(false);
  async function apuntar() {
    setApuntando(true);
    setError("");
    try {
      onCambio(await api.post<ReclamacionVenta>(`/reclamaciones-venta/${r.id}/apuntes`, { texto: texto.trim() }));
      setTexto("");
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo apuntar.");
    } finally {
      setApuntando(false);
    }
  }
  return (
    <>
      {puede && (
        <div className="nuevo-apunte">
          <div className="rejilla"><Campo etiqueta="Qué se ha hecho o qué se ha hablado" id="rv_apunte" ancho={6}><textarea id="rv_apunte" rows={3} maxLength={1000} value={texto} onChange={(e) => setTexto(e.target.value)} /></Campo></div>
          <button type="button" className="btn small" disabled={!texto.trim() || apuntando} onClick={() => void apuntar()}>{apuntando ? "Apuntando…" : "Apuntar"}</button>
          {error && <p className="aviso error" role="alert">{error}</p>}
        </div>
      )}
      <ol className="seguimiento" aria-label="Seguimiento">
        {r.apuntes.map((a) => (
          <li key={a.id} className={a.automatico ? "automatico" : undefined}>
            <span className="cuando">{fechaHora(a.en)}</span>
            <div><strong>{a.usuario}</strong><p>{a.texto}</p></div>
          </li>
        ))}
      </ol>
    </>
  );
}
