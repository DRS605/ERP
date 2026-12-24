import { useCallback, useEffect, useState, type ReactNode } from "react";
import { AceptarPresupuesto } from "../components/AceptarPresupuesto";
import { Confirmacion } from "../components/BajaTercero";
import { nombreIncoterm } from "../components/CabeceraVenta";
import { useControlRiesgo } from "../components/ControlRiesgo";
import { CerrarPresupuesto } from "../components/DarPorServido";
import { CampoValidez } from "../components/DatosPresupuesto";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento, LineasLeidas, TotalesLeidos } from "../components/DocumentoLeido";
import { pestanasEditables, useEdicionPresupuesto } from "../components/EdicionPresupuesto";
import { Enlace } from "../components/Enlace";
import { EnviarDocumento } from "../components/EnviarDocumento";
import { facturasEmitidas } from "../components/FacturarAlbaranes";
import { Campo, Ficha, type Pestana } from "../components/Ficha";
import { TrazaDocumento } from "../components/TrazaDocumento";
import { cargoEscrito, cuerpoCargo } from "../lib/cargosVenta";
import { textoCentro } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { PORTES } from "../lib/comercioExterior";
import { cantidad, fecha, fechaHora } from "../lib/format";
import { EN_ESPANOL, nombreDeIdioma } from "../lib/idiomas";
import { descargarListado } from "../lib/listadoTerceros";
import { ContextoMoneda, dineroEn, monedaDe, textoMoneda } from "../lib/moneda";
import { textoCarga } from "../lib/pedidosVenta";
import { avanceDe, escritoEn, formularioDePresupuesto, situacionPresupuesto, type LineaPresupuesto, type Presupuesto } from "../lib/presupuestos";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Cliente } from "../lib/tipos";
import { useToast } from "../lib/toast";

interface Props {
  id: string;
  /** Se abre para mandarlo al cliente. */
  enviar?: boolean;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
  /** Pasa a otro presupuesto: la versión nueva, o la anterior al borrar esta. */
  onAbrir: (id: string) => void;
}

/** Un presupuesto: qué se le ofrece al cliente y hasta cuándo, si ya lo tiene, qué ha contestado y en qué ha acabado. Se cambia mientras es un borrador; después, con otra versión. */
export function FichaPresupuesto({ id, ...resto }: Props) {
  const [presupuesto, setPresupuesto] = useState<Presupuesto | null>(null);
  const [error, setError] = useState("");
  const leer = useCallback(() => api.get<Presupuesto>(`/presupuestos/${id}`).then(setPresupuesto), [id]);
  useEffect(() => {
    let vigente = true;
    api.get<Presupuesto>(`/presupuestos/${id}`).then((p) => vigente && setPresupuesto(p)).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [id]);
  if (!presupuesto) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Presupuesto" pestanas={[{ id: "presupuesto", titulo: "Presupuesto", contenido: espera }]} onGuardar={() => undefined} onCerrar={resto.onCerrar} soloLectura />;
  }
  return <Abierto presupuesto={presupuesto} {...resto} onCambio={(p) => { if (p) setPresupuesto(p); else void leer(); resto.onCambio(); }} />;
}

type Dialogo = "aceptar" | "rechazar" | "cerrar" | "enviar" | "eliminar" | null;

function Abierto({ presupuesto: p, enviar, onCerrar, onCambio, onAbrir }: Omit<Props, "id" | "onCambio"> & { presupuesto: Presupuesto; onCambio: (cambiado?: Presupuesto) => void }) {
  const toast = useToast();
  const ir = useIr();
  const riesgo = useControlRiesgo();
  const puede = sesion.tienePermiso("factura.emitir");
  const esBorrador = p.estado === "Borrador";
  const edita = puede && esBorrador;
  const [dialogo, setDialogo] = useState<Dialogo>(enviar && p.abierto ? "enviar" : null);
  const edicion = useEdicionPresupuesto(edita, () => formularioDePresupuesto(p), p);
  const { form, setForm, poner, setCliente, maestros, suIva, cargos } = edicion;
  const { empezar } = cargos;
  useEffect(() => {
    if (!p.abierto) return;
    api.get<Cliente>(`/clientes/${p.clienteId}`).then((c) => setCliente(c ?? null)).catch(() => undefined);
  }, [p.clienteId, p.abierto, setCliente]);
  useEffect(() => {
    setForm(formularioDePresupuesto(p));
    empezar(p.clienteId, p.cargos);
  }, [p, empezar, setForm]);

  const suyo = formularioDePresupuesto(p);
  const deOtro = edicion.eligiendo || (!!edicion.cliente && edicion.cliente.id !== p.clienteId);
  const seguimiento = !edita && (form.validez !== suyo.validez || form.notasInternas !== suyo.notasInternas);
  const cambiado = edita ? deOtro || escritoEn(form, suIva) !== escritoEn(suyo, suIva) || JSON.stringify(cargos.cuerpo().cargos) !== JSON.stringify((p.cargos ?? []).map((c) => cuerpoCargo(cargoEscrito(c)))) : seguimiento;

  async function guardar() {
    const g = edita ? await api.put<Presupuesto>(`/presupuestos/${p.id}`, edicion.cuerpo())
      : await api.put<Presupuesto>(`/presupuestos/${p.id}/seguimiento`, { validez: form.validez || p.validez, notasInternas: form.notasInternas.trim() || null });
    onCambio(g);
    toast("Presupuesto guardado.", "ok");
  }
  /** Lo que se ha escrito se guarda antes de mandarlo o de aceptarlo. */
  const alDia = (que: Exclude<Dialogo, null>) => async () => { if (cambiado) await guardar(); setDialogo(que); };
  const hacer = (que: string, dicho: string) => async () => { onCambio(await api.post<Presupuesto>(`/presupuestos/${p.id}/${que}`, {})); setDialogo(null); toast(dicho, "ok"); };
  async function otraVersion() {
    const nueva = await api.post<{ id: string; version: number }>(`/presupuestos/${p.id}/version`, {});
    onCambio();
    toast(`Versión ${nueva.version} en borrador: cámbiala y mándasela.`, "ok");
    onAbrir(nueva.id);
  }
  const avisando = (accion: () => Promise<unknown>) => () => void accion().catch((e: Error) => toast(e.message, "err"));
  const imprimir = (consulta = "") => descargarListado(`/presupuestos/${p.id}/pdf${consulta}`, `Presupuesto-${p.numeroCompleto.replace(/[/\s]/g, "-")}.pdf`);

  const c = p.cabecera;
  const situacion = situacionPresupuesto(p);
  const { pedido, entregado, cerrado } = avanceDe(p);
  // El cliente ha aceptado una parte: lo demás se puede pedir o entregar, o ya no lo quiere.
  const falta = p.estado === "Aceptado" && !!p.conPendiente;
  const versiones = p.versiones ?? [];
  const ultima = p.estado === "Sustituido" ? versiones[0] : undefined;
  const centro = maestros.centros.find((x) => x.id === c?.centroCosteId);
  const enviado = p.enviadoEn && <>{fechaHora(p.enviadoEn)}{p.enviadoA && ` a ${p.enviadoA}`}</>;
  const datos: [string, ReactNode][] = [
    ["Cliente", !edita && <Enlace a={`/clientes/${p.clienteId}`}>{p.clienteNombre}</Enlace>], ["Se factura a", !edita && p.facturarAId && <Enlace a={`/clientes/${p.facturarAId}`}>{p.facturarANombre}</Enlace>], ["Enviado", enviado],
    ...(edita ? [] : [
      ["Fecha", fecha(p.fecha)], ["Vale hasta", !(puede && p.abierto) && fecha(p.validez)], ["Su referencia", c?.referencia], ["A la atención de", c?.atencionDe], ["Plazo de entrega", c?.plazoEntrega],
      ["Almacén", c?.almacenId && <Enlace a={`/almacenes/${c.almacenId}`}>{c.almacenNombre ?? "Almacén"}</Enlace>], ["Comercial", c?.comercialNombre], ["Forma de pago", c?.formaPagoNombre ?? p.formaPagoCliente], ["Divisa", textoMoneda(p)],
      ["Centro de coste", centro && textoCentro(centro)],
    ] as [string, ReactNode][]),
    ["Se le manda en", nombreDeIdioma(p.idioma).toLowerCase()], ["Lleva", !cambiado && textoCarga(p.carga, cantidad)],
  ];

  const editables = edita ? pestanasEditables(edicion, { suAlmacen: c?.almacenId ?? "" }) : null;
  const documentos: Pestana = { id: "documentos", titulo: "Documentos relacionados", contenido: <TrazaDocumento tipo="Presupuesto" id={p.id} version={`${p.situacion}${p.lineas.reduce((t, l) => t + (l.cantidadServida ?? 0) + (l.cantidadPedida ?? 0), 0)}`} /> };
  const avance: { titulo: string; valor: (l: LineaPresupuesto) => number | undefined }[] = [
    ...(pedido ? [{ titulo: "En pedidos", valor: (l: LineaPresupuesto) => l.cantidadPedida }] : []), ...(entregado ? [{ titulo: "Entregado", valor: (l: LineaPresupuesto) => l.cantidadServida }] : []),
    ...(falta ? [{ titulo: "Falta", valor: (l: LineaPresupuesto) => l.pendiente }] : []),
  ];
  const leidas: Pestana = {
    id: "presupuesto", titulo: "Presupuesto",
    contenido: (
      <>
        {p.situacion === "Caducado" && <p className="aviso error" role="note">Valía hasta el {fecha(p.validez)}. Dale más días si los precios se mantienen, o haz una versión nueva.</p>}
        {p.estado === "Rechazado" && <p className="aviso error" role="note">El cliente lo rechazó{p.rechazadoEn && ` el ${fechaHora(p.rechazadoEn)}`}{p.motivoRechazo ? `: ${p.motivoRechazo}` : "."}</p>}
        {ultima && <p className="aviso" role="note"><span>Ya no vale: hay una versión más nueva, la <Enlace a={`/presupuestos/${ultima.id}`} className="mono">{ultima.numeroCompleto}</Enlace>.</span></p>}
        <DatosDocumento datos={datos} />
        {puede && p.abierto && <div className="rejilla"><CampoValidez form={form} poner={poner} /></div>}
        <h3 className="seccion-ficha">Lo que se ofrece</h3>
        <LineasLeidas titulo="Lo que se ofrece" lineas={p.lineas} totales={p.totales} avance={avance}
          nota={(l) => !!l.cantidadCerrada && <span className="dato-menor">Ya no {l.cantidadCerrada === 1 ? "se espera" : "se esperan"} {cantidad(l.cantidadCerrada)}{l.motivoCerrada && `: ${l.motivoCerrada}`}</span>} />
        <TotalesLeidos totales={p.totales} lineas={p.lineas} cargos={p.cargos} enLaFactura={cargos.enLaFactura} />
        {p.mencionPlastico && <p className="mencion-documento">{p.mencionPlastico}</p>}
      </>
    ),
  };
  if (editables) {
    editables.presupuesto.contenido = <>{editables.presupuesto.contenido}<DatosDocumento datos={datos} />{!cambiado && p.mencionPlastico && <p className="mencion-documento">{p.mencionPlastico}</p>}</>;
  }
  const pestanas: Pestana[] = [
    editables?.presupuesto ?? leidas,
    editables?.envio ?? {
      id: "envio", titulo: "Envío",
      contenido: c && (c.direccionEnvio || c.transportistaNombre || c.incoterm || c.portes !== "NoAplica") ? <DatosDocumento datos={[
        ["Dirección de envío", c.direccionEnvio], ["Transportista", c.transportistaNombre && (c.transportistaId ? <Enlace a={`/transportistas/${c.transportistaId}`}>{c.transportistaNombre}</Enlace> : c.transportistaNombre)],
        ["Portes", c.portes !== "NoAplica" && PORTES.find((x) => x.valor === c.portes)?.nombre], ["Incoterm", nombreIncoterm(c.incoterm)],
      ]} /> : <p className="vacio-ficha">Se entrega en el domicilio del cliente.</p>,
    },
    documentos,
    ...(versiones.length > 0 ? [{ id: "versiones", titulo: "Versiones", contenido: <Versiones presupuesto={p} /> }] : []),
    editables?.notas ?? {
      id: "notas", titulo: "Notas",
      contenido: (
        <>
          {c?.observaciones && <><h3 className="seccion-ficha">Observaciones</h3><p className="observaciones-documento">{c.observaciones}</p></>}
          {puede ? <div className="rejilla"><Campo etiqueta="Notas internas" id="pr_notas" ancho={6}><textarea id="pr_notas" rows={5} value={form.notasInternas} onChange={(e) => poner({ notasInternas: e.target.value })} /></Campo></div>
            : c?.notasInternas ? <><h3 className="seccion-ficha">Notas internas</h3><p className="observaciones-documento">{c.notasInternas}</p></>
            : !c?.observaciones && <p className="vacio-ficha">Sin notas.</p>}
        </>
      ),
    },
  ];

  const entregar = () => ir?.(`/albaranes/nuevo?presupuesto=${p.id}`);
  const pedir = () => ir?.(`/pedidos-venta/nuevo?presupuesto=${p.id}`);
  // Se sigue como se empezó; de la otra forma también se puede.
  const [seguir, otraForma] = pedido || !entregado ? [{ texto: "Pedir lo que falta", onHacer: pedir }, { texto: "Entregar lo que falta", onHacer: entregar }] : [{ texto: "Entregar lo que falta", onHacer: entregar }, { texto: "Pedir lo que falta", onHacer: pedir }];
  const principal = !puede ? undefined
    : esBorrador ? { texto: "Enviar al cliente", onHacer: alDia("enviar") }
    : p.abierto ? { texto: "Aceptar", onHacer: alDia("aceptar") }
    : falta && ir ? seguir : undefined;
  return (
    <ContextoMoneda.Provider value={edita ? edicion.moneda : monedaDe(p)}>
      <Ficha titulo={`Presupuesto ${p.numeroCompleto}`} sigueAbierta soloLectura={!puede || (!p.abierto && !cambiado)} onCerrar={onCerrar} onGuardar={guardar} principal={principal}
        subtitulo={<><span>{p.clienteNombre}</span><span>· {fecha(p.fecha)}</span><span className={`pill ${situacion.clase}`}>{situacion.nombre}</span></>}
        acciones={
          <>
            {edita && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("eliminar")}>Eliminar</button>}
            {puede && p.abierto && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("rechazar")}>Rechazar</button>}
            {puede && p.estado === "Enviado" && <button type="button" className="btn small terciario" onClick={avisando(hacer("borrador", "Vuelve a ser un borrador."))}>Volver a borrador</button>}
            {puede && falta && <button type="button" className="btn small terciario" onClick={() => setDialogo("cerrar")}>Dar por cerrado</button>}
            {puede && (p.estado === "Rechazado" || (p.estado === "Aceptado" && cerrado)) && <button type="button" className="btn small terciario" onClick={avisando(hacer("reabrir", p.estado === "Rechazado" ? "Vuelve a estar pendiente." : "Lo que faltaba se puede volver a pedir."))}>Volver a abrir</button>}
            {puede && (p.estado === "Enviado" || p.estado === "Rechazado") && <button type="button" className="btn small terciario" onClick={avisando(otraVersion)}>Versión nueva</button>}
            {puede && ir && <button type="button" className="btn small terciario" onClick={() => ir(`/presupuestos/nuevo?copia=${p.id}`)}>Copiar</button>}
            {(!edita && p.estado !== "Sustituido") && <button type="button" className="btn small terciario" onClick={avisando(alDia("enviar"))}>Enviar</button>}
            {nombreDeIdioma(p.idioma) && <button type="button" className="btn small terciario" onClick={avisando(() => imprimir(EN_ESPANOL))}>Imprimir en español</button>}
            <button type="button" className="btn small secondary" onClick={avisando(() => imprimir())}>Imprimir</button>
            {edita && <button type="button" className="btn small secondary" onClick={avisando(alDia("aceptar"))}>Aceptar</button>}
            {puede && falta && ir && <button type="button" className="btn small secondary" onClick={otraForma.onHacer}>{otraForma.texto}</button>}
          </>
        }
        pestanas={pestanas} />
      {dialogo === "aceptar" && (
        <AceptarPresupuesto presupuesto={p} riesgo={riesgo} onCerrar={() => setDialogo(null)} onAlbaran={entregar} onParte={pedir}
          onPedido={(pedido) => { onCambio(); setDialogo(null); toast(`Pedido ${pedido.numeroCompleto} ${pedido.estado === "Borrador" ? "en borrador" : "confirmado"}.`, "ok"); ir?.(`/pedidos-venta/${pedido.id}`); }}
          onFactura={(f) => { onCambio(); setDialogo(null); toast(facturasEmitidas([f]), "ok"); }} />
      )}
      {dialogo === "rechazar" && (
        <DialogoMotivo titulo={`Rechazar ${p.numeroCompleto}`} textoAceptar="Rechazar" onCancelar={() => setDialogo(null)}
          onAceptar={async (motivo) => { onCambio(await api.post<Presupuesto>(`/presupuestos/${p.id}/rechazar`, { motivo })); setDialogo(null); toast("Presupuesto rechazado.", "ok"); }}>
          Deja de estar pendiente. Si el cliente cambia de idea se puede volver a abrir, o hacer otra versión.
        </DialogoMotivo>
      )}
      {dialogo === "cerrar" && <CerrarPresupuesto presupuesto={p} onCerrar={() => setDialogo(null)} onHecho={(q) => { onCambio(q); setDialogo(null); toast("Lo que faltaba ya no se espera.", "ok"); }} />}
      {dialogo === "eliminar" && (
        <Confirmacion titulo={`Eliminar ${p.numeroCompleto}`} textoAceptar="Eliminar" peligro onCancelar={() => setDialogo(null)}
          onAceptar={async () => {
            await api.del(`/presupuestos/${p.id}`);
            setDialogo(null);
            toast("Presupuesto eliminado.", "ok");
            onCambio();
            const antes = versiones.find((v) => v.id !== p.id);
            if (antes) onAbrir(antes.id); else onCerrar();
          }}>
          El borrador se borra del todo.{versiones.length > 1 ? " La versión anterior vuelve a estar como estaba." : ""}
        </Confirmacion>
      )}
      {dialogo === "enviar" && (
        <EnviarDocumento que={`el presupuesto ${p.numeroCompleto}`} ruta={`/presupuestos/${p.id}`} idioma={p.idioma} onCerrar={() => setDialogo(null)} onEnviado={() => onCambio()}
          otra={esBorrador ? { texto: "Ya lo tiene: marcarlo como enviado", titulo: "No se manda ningún correo", onHacer: hacer("enviado", "Marcado como enviado.") } : undefined} />
      )}
      {riesgo.dialogo}
    </ContextoMoneda.Provider>
  );
}

/** Lo que se le ha ido ofreciendo, de lo último a lo primero. */
function Versiones({ presupuesto: p }: { presupuesto: Presupuesto }) {
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha" aria-label="Versiones del presupuesto">
        <thead><tr><th>Versión</th><th>Número</th><th>Fecha</th><th>Estado</th><th className="num">Total</th></tr></thead>
        <tbody>
          {p.versiones?.map((v) => (
            <tr key={v.id} aria-current={v.id === p.id || undefined}>
              <td data-titulo="Versión">{v.version}</td>
              <td data-titulo="Número">{v.id === p.id ? <strong className="mono">{v.numeroCompleto}</strong> : <Enlace a={`/presupuestos/${v.id}`} className="mono">{v.numeroCompleto}</Enlace>}</td>
              <td data-titulo="Fecha">{fecha(v.fecha)}</td>
              <td data-titulo="Estado"><span className={`pill ${situacionPresupuesto(v).clase}`}>{situacionPresupuesto(v).nombre}</span></td>
              <td data-titulo="Total" className="num">{dineroEn(v.divisa).dinero(v.total)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
