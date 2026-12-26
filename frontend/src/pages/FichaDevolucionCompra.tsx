import { useEffect, useMemo, useState, type ReactNode } from "react";
import { pestanaAdjuntos } from "../components/AdjuntosDeCompra";
import { ProveedorDocumento, useMaestrosCompra } from "../components/CabeceraCompra";
import { DocumentosDeCompensacion, ReponerDevolucionCompra, VincularRectificativa } from "../components/CompensacionDevolucionCompra";
import { CamposDevolucionCompra, CamposNotasDevolucionCompra, CamposTransporteDevolucionCompra, PORTES_DEVOLUCION } from "../components/DatosDevolucionCompra";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento } from "../components/DocumentoLeido";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { EnviarDocumento } from "../components/EnviarDocumento";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { causaDeLinea, LineasDevolucionCompra } from "../components/LineasDevolucionCompra";
import { Modal } from "../components/Modal";
import { OtrosDisenos } from "../components/OtrosDisenos";
import { TotalDocumento } from "../components/TotalDocumento";
import { api } from "../lib/cliente";
import {
  COMPENSACIONES, cuerpoDevolucionCompra, ESTADOS_DEVOLUCION_COMPRA, faltaEnDevolucionCompra, formularioDeDevolucionCompra, nombreCausa, usePorDevolver,
  type CompensacionDevolucion, type DevolucionCompra, type FormularioDevolucionCompra, type FuenteDeDevolucion,
} from "../lib/devolucionesCompra";
import { cantidad, fecha, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { EN_ESPANOL, nombreDeIdioma } from "../lib/idiomas";
import { descargarListado } from "../lib/listadoTerceros";
import { ContextoMoneda, dineroEn, monedaDe, textoMoneda } from "../lib/moneda";
import { DECIMALES_PRECIO, textoDescuento } from "../lib/pedidosCompra";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import type { Opcion } from "../lib/tipos";
import { cantidadCon } from "../lib/unidades";

interface Props {
  id: string;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
}

/** Una devolución a proveedor: qué se devuelve, de qué albaranes, cuándo salió y con qué la compensa el proveedor. Mientras no sale del almacén se puede cambiar entera. */
export function FichaDevolucionCompra({ id, onCerrar, onCambio }: Props) {
  const [devolucion, setDevolucion] = useState<DevolucionCompra | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    api.get<DevolucionCompra>(`/compras/devoluciones/${id}`).then((d) => vigente && setDevolucion(d)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [id]);
  if (!devolucion) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Devolución a proveedor" pestanas={[{ id: "devolucion", titulo: "Devolución", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  return <Abierta devolucion={devolucion} onCerrar={onCerrar} onCambio={(d) => { setDevolucion(d); onCambio(); }} />;
}

const escrita = (f: FormularioDevolucionCompra, conLineas: boolean) => JSON.stringify(cuerpoDevolucionCompra(f, conLineas));

function Abierta({ devolucion: d, onCerrar, onCambio }: { devolucion: DevolucionCompra; onCerrar: () => void; onCambio: (cambiada: DevolucionCompra) => void }) {
  const toast = useToast();
  const ir = useIr();
  const puede = sesion.tienePermiso("compra.gestionar");
  const edita = puede && d.estado !== "Anulada";
  const preparada = d.estado === "Preparada";
  const abona = sesion.tienePermiso("gasto.gestionar");
  const [form, setForm] = useState<FormularioDevolucionCompra>(() => formularioDeDevolucionCompra(d));
  const [dialogo, setDialogo] = useState<"salida" | "anular" | "cerrar" | "reponer" | "vincular" | "enviar" | null>(null);
  const maestros = useMaestrosCompra(edita);
  useEffect(() => setForm(formularioDeDevolucionCompra(d)), [d]);
  const poner = (cambio: Partial<FormularioDevolucionCompra>) => setForm((f) => ({ ...f, ...cambio }));
  const guardada = useMemo(() => escrita(formularioDeDevolucionCompra(d), preparada), [d, preparada]);
  const cambiada = edita && escrita(form, preparada) !== guardada;

  async function guardar() {
    const falta = faltaEnDevolucionCompra(form, preparada);
    if (falta) throw new ErrorFicha(falta, "devolucion");
    onCambio(await api.put<DevolucionCompra>(`/compras/devoluciones/${d.id}`, { ...cuerpoDevolucionCompra(form, preparada), proveedorId: d.proveedorId }));
    toast("Devolución guardada.", "ok");
  }
  /** Lo escrito se guarda antes de seguir. */
  const antes = (que: typeof dialogo) => async () => { if (cambiada) await guardar(); setDialogo(que); };
  const hacer = (que: "anular" | "cerrar" | "reabrir" | "salida" | "compensacion", mensaje: string) => async (cuerpo: object = {}) => {
    onCambio(await api.post<DevolucionCompra>(`/compras/devoluciones/${d.id}/${que}`, cuerpo));
    setDialogo(null);
    toast(mensaje, "ok");
  };
  const avisando = (accion: () => Promise<unknown>) => () => void accion().catch((e: Error) => toast(e.message, "err"));
  const abonar = async () => {
    if (cambiada) await guardar();
    ir?.(`/facturas-compra/nuevo?devoluciones=${d.id}`);
  };
  const imprimir = async (consulta = "") => {
    if (cambiada) await guardar();
    await descargarListado(`/compras/devoluciones/${d.id}/pdf${consulta}`, `Devolucion-${d.numeroCompleto.replace(/\//g, "-")}.pdf`);
  };
  const compensarCon = (compensacion: CompensacionDevolucion) => hacer("compensacion", compensacion === "Abono" ? "Pendiente de abono." : "Pendiente de reposición.")({ compensacion });

  const estado = ESTADOS_DEVOLUCION_COMPRA[d.estado];
  const pendiente = d.estado === "PorAbonar" || d.estado === "PorReponer";
  const sinCompensar = d.abonos.length === 0 && d.reposiciones.length === 0;
  const datos: [string, ReactNode][] = [
    ["Salida del almacén", d.fechaSalida && fecha(d.fechaSalida)],
    ["Almacén de salida", !preparada && d.almacen?.nombre],
    [d.albaranes.length === 1 ? "Albarán" : "Albaranes", d.albaranes.length > 0 && <DocumentosEnlazados documentos={d.albaranes.map((a) => ({ id: a.id, numero: a.numeroCompleto, estado: a.estado ?? undefined }))} base="/albaranes-compra" />],
    ["Compensación", !preparada && COMPENSACIONES.find((c) => c.valor === d.compensacion)?.nombre],
    ["Divisa", textoMoneda({ divisa: d.divisa, cambio: d.cambio })],
    ...(edita ? [] : [["Causa", nombreCausa(d.causa)], ["Descripción", d.explicacion], ["Autorización", d.autorizacion], ["Referencia del proveedor", d.referencia]] as [string, ReactNode][]),
  ];

  return (
    <ContextoMoneda.Provider value={monedaDe({ divisa: d.divisa, cambio: d.cambio })}>
      <Ficha titulo={`Devolución ${d.numeroCompleto}`} sigueAbierta soloLectura={!edita} onCerrar={onCerrar} onGuardar={guardar}
        principal={preparada && edita ? { texto: "Registrar salida", onHacer: antes("salida") } : d.estado === "PorAbonar" && abona && ir ? { texto: "Registrar abono", onHacer: abonar } : d.estado === "PorReponer" && edita ? { texto: "Recibir reposición", onHacer: antes("reponer") } : undefined}
        subtitulo={<><span>{d.proveedorTexto}</span><span>· {fecha(d.fecha)}</span><span className={`pill ${estado.clase}`}>{estado.nombre}</span></>}
        acciones={
          <>
            {edita && sinCompensar && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("anular")}>Anular</button>}
            {edita && pendiente && <button type="button" className="btn small terciario" onClick={() => setDialogo("cerrar")}>Cerrar sin compensar</button>}
            {edita && d.estado === "Cerrada" && <button type="button" className="btn small terciario" onClick={avisando(() => hacer("reabrir", "Devolución abierta de nuevo.")())}>Volver a abrir</button>}
            {edita && d.estado === "PorAbonar" && d.abonos.length === 0 && <button type="button" className="btn small terciario" onClick={avisando(() => compensarCon("Reposicion"))}>Cambiar a reposición</button>}
            {edita && d.estado === "PorReponer" && <button type="button" className="btn small terciario" onClick={avisando(() => compensarCon("Abono"))}>Cambiar a abono</button>}
            {puede && d.estado !== "Anulada" && <button type="button" className="btn small terciario" onClick={avisando(antes("enviar"))}>Enviar</button>}
            {nombreDeIdioma(d.idioma) && <button type="button" className="btn small terciario" onClick={avisando(() => imprimir(EN_ESPANOL))}>Imprimir en español</button>}
            {d.compensacion === "Abono" && <button type="button" className="btn small terciario" onClick={avisando(() => imprimir("?valorado=false"))}>Imprimir sin precios</button>}
            <button type="button" className="btn small secondary" onClick={avisando(() => imprimir())}>Imprimir</button>
            <OtrosDisenos tipo="DevolucionCompra" onElegir={(diseno) => avisando(() => imprimir(`?diseno=${diseno}`))()} />
          </>
        }
        pestanas={[
          {
            id: "devolucion", titulo: "Devolución",
            contenido: (
              <>
                {d.estado === "Anulada" && <p className="aviso error" role="note">Anulada{d.cerradaEn && ` el ${fechaHora(d.cerradaEn)}`}: {d.motivoCierre}.</p>}
                {d.estado === "Cerrada" && <p className="aviso" role="note">Cerrada sin compensar{d.cerradaEn && ` el ${fechaHora(d.cerradaEn)}`}: {d.motivoCierre}.</p>}
                {d.estado === "Descontada" && <p className="aviso" role="note">Mercancía sin facturar: descontada de lo pendiente de facturar. No procede abono.</p>}
                <ProveedorDocumento proveedor={{ id: d.proveedorId, nombre: d.proveedorTexto }} />
                <DatosDocumento datos={datos} />
                {edita && <CamposDevolucionCompra form={form} poner={poner} maestros={maestros} de={d} />}
                <h3 className="seccion-ficha">{preparada ? "Mercancía por devolver" : "Mercancía devuelta"}</h3>
                {preparada && edita ? <PorSalir devolucion={d} form={form} poner={poner} almacenes={maestros.almacenes} /> : <Devueltas devolucion={d} />}
                <DocumentosDeCompensacion titulo="Abono del proveedor" base="/facturas-compra" documentos={d.abonos} onDesvincular={abona && d.estado !== "Anulada" ? (a) => avisando(async () => {
                  onCambio(await api.del<DevolucionCompra>(`/compras/devoluciones/${d.id}/abonos/${a.id}`));
                  toast(`Rectificativa ${a.numeroCompleto} desvinculada.`, "ok");
                })() : undefined} />
                <DocumentosDeCompensacion titulo="Reposición del proveedor" base="/albaranes-compra" documentos={d.reposiciones} />
                {d.estado === "PorAbonar" && abona && <p><button type="button" className="btn small secondary" onClick={() => setDialogo("vincular")}>Vincular una rectificativa registrada</button></p>}
              </>
            ),
          },
          {
            id: "transporte", titulo: "Transporte",
            contenido: edita ? <CamposTransporteDevolucionCompra form={form} poner={poner} maestros={maestros} de={d} /> : d.transportista?.nombre || d.matricula || d.bultos || d.pesoKg ? (
              <DatosDocumento datos={[
                ["Transportista", d.transportista?.id ? <Enlace a={`/transportistas/${d.transportista.id}`}>{d.transportista.nombre}</Enlace> : d.transportista?.nombre], ["Portes", d.portes !== "NoAplica" && PORTES_DEVOLUCION.find((p) => p.valor === d.portes)?.nombre],
                ["Matrícula", d.matricula], ["Bultos", d.bultos], ["Peso", d.pesoKg && `${cantidad(d.pesoKg)} kg`],
              ]} />
            ) : <p className="vacio-ficha">Sin datos del transporte.</p>,
          },
          {
            id: "notas", titulo: "Notas",
            contenido: edita ? <CamposNotasDevolucionCompra form={form} poner={poner} /> : d.observaciones || d.notasInternas ? (
              <>
                {d.observaciones && <><h3 className="seccion-ficha">Observaciones</h3><p className="observaciones-documento">{d.observaciones}</p></>}
                {d.notasInternas && <><h3 className="seccion-ficha">Notas internas</h3><p className="observaciones-documento">{d.notasInternas}</p></>}
              </>
            ) : <p className="vacio-ficha">Sin notas.</p>,
          },
          pestanaAdjuntos(`devoluciones/${d.id}`, puede),
        ]} />
      {dialogo === "salida" && <Salida devolucion={d} onCerrar={() => setDialogo(null)} onHacer={hacer("salida", "Salida del almacén registrada.")} />}
      {dialogo === "cerrar" && (
        <DialogoMotivo titulo={`Cerrar ${d.numeroCompleto} sin compensar`} textoAceptar="Cerrar sin compensar" onAceptar={(motivo) => hacer("cerrar", "Devolución cerrada sin compensar.")({ motivo })} onCancelar={() => setDialogo(null)}>
          {sinCompensar ? "La devolución" : "La parte pendiente"} no se abonará ni se repondrá. La devolución se puede volver a abrir.
        </DialogoMotivo>
      )}
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular ${d.numeroCompleto}`} textoAceptar="Anular" onAceptar={(motivo) => hacer("anular", "Devolución anulada.")({ motivo })} onCancelar={() => setDialogo(null)}>
          {preparada ? "La mercancía permanece en el almacén." : "La mercancía vuelve a las existencias y sus albaranes, a la cantidad recibida."} La devolución conserva su número.
        </DialogoMotivo>
      )}
      {dialogo === "vincular" && <VincularRectificativa devolucion={d} onCerrar={() => setDialogo(null)} onHecho={(x) => { onCambio(x); setDialogo(null); toast("Rectificativa vinculada.", "ok"); }} />}
      {dialogo === "reponer" && (
        <ReponerDevolucionCompra devolucion={d} maestros={maestros} onCerrar={() => setDialogo(null)} onHecho={(albaran) => {
          setDialogo(null);
          toast(`Albarán ${albaran.numeroCompleto} registrado.`, "ok");
          avisando(async () => onCambio(await api.get<DevolucionCompra>(`/compras/devoluciones/${d.id}`)))();
        }} />
      )}
      {dialogo === "enviar" && <EnviarDocumento que={`la devolución ${d.numeroCompleto}`} ruta={`/compras/devoluciones/${d.id}`} idioma={d.idioma} de="del proveedor" onCerrar={() => setDialogo(null)} />}
    </ContextoMoneda.Provider>
  );
}

/** Lo que lleva mientras no sale: lo de sus albaranes y, si se pide, lo de todos los del proveedor. */
function PorSalir({ devolucion: d, form, poner, almacenes }: { devolucion: DevolucionCompra; form: FormularioDevolucionCompra; poner: (cambio: Partial<FormularioDevolucionCompra>) => void; almacenes: Opcion[] }) {
  const [todo, setTodo] = useState(false);
  const [texto, setTexto] = useState("");
  const fuente = useMemo<FuenteDeDevolucion | null>(() => {
    const suyos = [...new Set(d.lineas.flatMap((l) => l.albaranId ?? []))];
    return todo && d.proveedorId ? { proveedorId: d.proveedorId } : suyos.length > 0 ? { albaranes: suyos } : null;
  }, [d, todo]);
  const { albaranes, error } = usePorDevolver(fuente, texto, d.id);
  return (
    <>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {todo ? (
        <div className="acciones-lista filtros-lista">
          <input className="buscador" type="search" aria-label="Buscar en la mercancía recibida" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} />
        </div>
      ) : d.proveedorId && <p><button type="button" className="btn small secondary" onClick={() => setTodo(true)}>Ver todos los albaranes del proveedor</button></p>}
      <LineasDevolucionCompra albaranes={(albaranes ?? []).filter((a) => a.divisa === d.divisa)} form={form} poner={poner} almacenes={almacenes} divisa={d.divisa} conSueltos={!!d.proveedorId} />
    </>
  );
}

/** Lo devuelto: con qué albarán se recibió, de qué lote era y cómo está de compensado. */
function Devueltas({ devolucion: d }: { devolucion: DevolucionCompra }) {
  const { dinero, unitario } = dineroEn(d.divisa);
  const conDescuento = d.lineas.some((l) => l.descuento || l.descuento2);
  const situacion = (l: DevolucionCompra["lineas"][number]) => [
    l.cantidadDescontada > 0 && `${cantidad(l.cantidadDescontada)} sin facturar`, l.cantidadAbonada > 0 && `${cantidad(l.cantidadAbonada)} con abono`, l.cantidadRepuesta > 0 && `${cantidad(l.cantidadRepuesta)} con reposición`,
    l.porCompensar > 0 && `${cantidad(l.porCompensar)} ${l.porCompensar === 1 ? "pendiente" : "pendientes"}`,
  ].filter(Boolean).join(" · ");
  const conSituacion = d.lineas.some((l) => situacion(l));
  return (
    <>
      <div className="tabla-desplazable">
        <table className="tabla-ficha tabla-lineas" aria-label="Mercancía devuelta">
          <thead><tr><th>Artículo</th><th>Albarán</th><th className="num">Cantidad</th><th className="num">Precio</th>{conDescuento && <th className="num">Dto. %</th>}<th className="num">Importe</th>{conSituacion && <th>Compensación</th>}</tr></thead>
          <tbody>
            {d.lineas.map((l) => (
              <tr key={l.id}>
                <td data-titulo="Artículo">
                  <div>
                    {l.productoId ? <Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace> : l.descripcion}
                    {l.referenciaProveedor && <span className="dato-menor">Ref. proveedor <span className="mono">{l.referenciaProveedor}</span></span>}
                    {l.lotes.length > 0 && <span className="dato-menor">{l.lotes.length === 1 ? "Lote" : "Lotes"} <span className="mono">{l.lotes.map((x) => (l.lotes.length === 1 ? x.codigo : `${x.codigo} (${cantidad(x.cantidad)})`)).join(", ")}</span></span>}
                    {causaDeLinea(l.causa, d.causa) && <span className="dato-menor">{causaDeLinea(l.causa, d.causa)}</span>}
                    {l.almacenNombre && l.almacenNombre !== d.almacen?.nombre && <span className="dato-menor">{l.almacenNombre}</span>}
                  </div>
                </td>
                <td data-titulo="Albarán">{l.albaranId && <Enlace a={`/albaranes-compra/${l.albaranId}`} className="mono entero">{l.albaranNumero}</Enlace>}</td>
                <td data-titulo="Cantidad" className="num">{cantidadCon(l.cantidad, l.unidad)}</td>
                <td data-titulo="Precio" className="num">{l.sinPrecio ? <span className="mal">Sin precio</span> : unitario(l.precioUnitario, DECIMALES_PRECIO)}</td>
                {conDescuento && <td data-titulo="Dto. %" className="num">{textoDescuento(l.descuento, l.descuento2)}</td>}
                <td data-titulo="Importe" className="num">{l.sinPrecio ? "" : dinero(l.importe)}</td>
                {conSituacion && <td data-titulo="Compensación">{situacion(l)}</td>}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="totales-documento">
        <TotalDocumento etiqueta="Valor, sin impuestos" valor={dinero(d.total)} fuerte={d.porCompensar === 0 || d.porCompensar === d.total} />
        {d.porCompensar > 0 && d.porCompensar !== d.total && <TotalDocumento etiqueta={d.compensacion === "Abono" ? "Pendiente de abono" : "Pendiente de reposición"} valor={dinero(d.porCompensar)} fuerte />}
      </div>
    </>
  );
}

/** La mercancía sale del almacén el día que se diga. */
function Salida({ devolucion: d, onHacer, onCerrar }: { devolucion: DevolucionCompra; onHacer: (cuerpo: object) => Promise<void>; onCerrar: () => void }) {
  const [dia, setDia] = useState(() => (d.fecha > hoyIso() ? d.fecha : hoyIso()));
  return (
    <Modal titulo={`Salida de ${d.numeroCompleto}`} textoGuardar="Registrar salida" onCerrar={onCerrar} onGuardar={() => onHacer({ fecha: dia || null })}>
      <p>La mercancía se descuenta de las existencias{d.almacen?.nombre ? ` de ${d.almacen.nombre}` : ""}. A partir de la salida, sus líneas no se pueden modificar.</p>
      <div className="rejilla"><Campo etiqueta="Fecha de salida" id="dp_salida" ancho={3}><input id="dp_salida" type="date" min={d.fecha} max={hoyIso()} value={dia} onChange={(e) => setDia(e.target.value)} /></Campo></div>
    </Modal>
  );
}
