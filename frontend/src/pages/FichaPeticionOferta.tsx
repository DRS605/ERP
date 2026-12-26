import { useEffect, useMemo, useState, type ReactNode } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { conElSuyo, useMaestrosCompra } from "../components/CabeceraCompra";
import { CamposNotas } from "../components/CabeceraVenta";
import { SelectorCentroCoste } from "../components/CentroCoste";
import { ComparativaOfertas } from "../components/ComparativaOfertas";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DireccionEnvio } from "../components/DireccionEnvio";
import { DatosDocumento } from "../components/DocumentoLeido";
import { EnviarDocumento } from "../components/EnviarDocumento";
import { EnviarPeticion } from "../components/EnviarPeticion";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { LineasPeticion } from "../components/LineasPeticion";
import { LineasSolicitud } from "../components/LineasSolicitud";
import { ConsultarOferta, RegistrarOferta } from "../components/OfertaProveedor";
import { OtrosDisenos } from "../components/OtrosDisenos";
import { ProveedoresPeticion, type AccionOferta } from "../components/ProveedoresPeticion";
import { useCampoSerie } from "../components/SelectorSerie";
import { PedidosHechos } from "../components/SolicitadoPorPedir";
import { api } from "../lib/cliente";
import { EURO } from "../lib/divisas";
import { fecha } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import {
  conPedidos, copiaDePeticion, cuerpoPeticion, faltaEnPeticion, formularioDePeticion, ofertasRecibidas, peticionAbierta, peticionDeSolicitado, peticionVacia, SITUACIONES_PETICION,
  type FormularioPeticion, type Oferta, type PeticionOferta,
} from "../lib/peticionesOferta";
import { gestionaCompras, type LineaPorPedir, type LineaSolicitudEscrita, type PedidoHecho } from "../lib/solicitudesCompra";
import type { Proveedor } from "../lib/tipos";
import { useToast } from "../lib/toast";

type Poner = (cambio: Partial<FormularioPeticion>) => void;

/** La cabecera: qué se pide, hasta cuándo se admiten ofertas y dónde y cuándo se necesita. */
function Cabecera({ form, poner, de, serie }: { form: FormularioPeticion; poner: Poner; de?: PeticionOferta; serie?: ReactNode }) {
  const { compradores, almacenes, centros } = useMaestrosCompra(true);
  return (
    <div className="rejilla">
      <Campo etiqueta="Asunto" id="po_asunto" ancho={6}><input id="po_asunto" maxLength={200} value={form.asunto} onChange={(e) => poner({ asunto: e.target.value })} /></Campo>
      {!de && <Campo etiqueta="Fecha" id="po_fecha"><input id="po_fecha" type="date" max={hoyIso()} value={form.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>}
      <Campo etiqueta="Fecha límite de las ofertas" id="po_limite"><input id="po_limite" type="date" min={form.fecha} value={form.fechaLimite} onChange={(e) => poner({ fechaLimite: e.target.value })} /></Campo>
      <Campo etiqueta="Fecha necesaria" id="po_necesaria"><input id="po_necesaria" type="date" min={form.fecha} value={form.fechaNecesaria} onChange={(e) => poner({ fechaNecesaria: e.target.value })} /></Campo>
      <Campo etiqueta="Comprador" id="po_comprador"><SelectorMaestro id="po_comprador" valor={form.compradorId} opciones={conElSuyo(compradores, de?.compradorId, de?.comprador)} vacioTexto={de ? "Sin asignar" : "Usuario actual"} onCambio={(compradorId) => poner({ compradorId })} /></Campo>
      {(almacenes.length > 1 || form.almacenId) && (
        <Campo etiqueta="Almacén de entrega" id="po_almacen"><SelectorMaestro id="po_almacen" valor={form.almacenId} opciones={conElSuyo(almacenes, de?.almacenId, de?.almacen)} onCambio={(almacenId) => poner({ almacenId })} /></Campo>
      )}
      {(centros.length > 0 || form.centroCosteId) && (
        <Campo etiqueta="Centro de coste" id="po_centro"><SelectorCentroCoste id="po_centro" centros={centros} valor={form.centroCosteId} onCambio={(centroCosteId) => poner({ centroCosteId })} vacio="Sin asignar" actual={de?.centroCoste} /></Campo>
      )}
      {serie}
      <Campo etiqueta="Dirección de entrega" id="po_dir" ancho={6}><DireccionEnvio id="po_dir" valor={form.direccionEntrega} direcciones={[]} etiqueta="Dirección de entrega" vacio="Según almacén" onCambio={(direccionEntrega) => poner({ direccionEntrega })} /></Campo>
    </div>
  );
}

function useFormulario(inicial: () => FormularioPeticion) {
  const [form, setForm] = useState<FormularioPeticion>(inicial);
  return {
    form, setForm,
    poner: ((cambio) => setForm((f) => ({ ...f, ...cambio }))) as Poner,
    setLineas: (cambio: (antes: LineaSolicitudEscrita[]) => LineaSolicitudEscrita[]) => setForm((f) => ({ ...f, lineas: cambio(f.lineas) })),
    setProveedores: (cambio: (antes: FormularioPeticion["proveedores"]) => FormularioPeticion["proveedores"]) => setForm((f) => ({ ...f, proveedores: cambio(f.proveedores) })),
  };
}
const comprobada = (form: FormularioPeticion) => {
  const falta = faltaEnPeticion(form);
  if (falta) throw new ErrorFicha(falta.texto, falta.pestana);
  return cuerpoPeticion(form);
};
const articulosDe = (form: FormularioPeticion) => form.lineas.map((l) => l.productoId).filter(Boolean);
const enParentesis = (titulo: string, n: number) => (n > 0 ? `${titulo} (${n})` : titulo);

/** Una petición nueva. Con ?copia= se repite otra; con ?solicitud= o ?lineas= sale con lo aprobado que falta por pedir. */
export function NuevaPeticionOferta({ consulta, onHecha, onCerrar }: { consulta: URLSearchParams; onHecha: (p: PeticionOferta) => void; onCerrar: () => void }) {
  const { form, setForm, poner, setLineas, setProveedores } = useFormulario(() => peticionVacia(hoyIso()));
  const [error, setError] = useState("");
  const numeracion = useCampoSerie("po_serie", "PeticionOferta", { centroId: form.centroCosteId });
  useEffect(() => {
    const [copia, solicitud, lineas] = ["copia", "solicitud", "lineas"].map((k) => consulta.get(k));
    const falla = (e: Error) => setError(e.message);
    if (copia) api.get<PeticionOferta>(`/compras/peticiones-oferta/${copia}`).then((p) => setForm(copiaDePeticion(p, hoyIso()))).catch(falla);
    if (!solicitud && !lineas) return;
    const elegidas = new Set(lineas?.split(","));
    api.get<LineaPorPedir[]>("/compras/solicitudes/por-pedir").then((l) => {
      const suyas = (Array.isArray(l) ? l : []).filter((x) => (solicitud ? x.solicitudId === solicitud : elegidas.has(x.lineaId)));
      if (suyas.length === 0) setError("Sin líneas pendientes de pedir.");
      else setForm(peticionDeSolicitado(suyas, hoyIso()));
    }).catch(falla);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  return (
    <Ficha titulo="Nueva petición de oferta" sigueAbierta textoGuardar="Crear petición" onCerrar={onCerrar}
      onGuardar={async () => onHecha(await api.post<PeticionOferta>("/compras/peticiones-oferta", { ...comprobada(form), serie: numeracion.serie }))}
      pestanas={[
        {
          id: "peticion", titulo: "Petición",
          contenido: (
            <>
              {error && <p className="aviso error" role="alert">{error}</p>}
              <Cabecera form={form} poner={poner} serie={numeracion.campo} />
              <h3 className="seccion-ficha">Líneas</h3>
              <LineasSolicitud enPeticion lineas={form.lineas} onCambio={setLineas} fecha={form.fecha} />
            </>
          ),
        },
        { id: "proveedores", titulo: enParentesis("Proveedores", form.proveedores.length), contenido: <ProveedoresPeticion proveedores={form.proveedores} articulos={articulosDe(form)} onCambio={setProveedores} /> },
        { id: "notas", titulo: "Notas", contenido: <CamposNotas form={form} poner={poner} salen="en la petición" /> },
      ]} />
  );
}

interface Props {
  id: string;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
  onRepetir: (id: string) => void;
}

/** Una petición de oferta: lo que se necesita, la respuesta de cada proveedor, la comparativa y la adjudicación. */
export function FichaPeticionOferta({ id, onCerrar, onCambio, onRepetir }: Props) {
  const [peticion, setPeticion] = useState<PeticionOferta | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    api.get<PeticionOferta>(`/compras/peticiones-oferta/${id}`).then((p) => vigente && setPeticion(p)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [id]);
  if (!peticion) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Petición de oferta" pestanas={[{ id: "peticion", titulo: "Petición", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  return <Abierta peticion={peticion} onCerrar={onCerrar} onRepetir={() => onRepetir(id)} onCambio={(p) => { setPeticion(p); onCambio(); }} />;
}

type Dialogo = "enviar" | "registrar-envio" | "anular" | "cerrar" | { accion: AccionOferta; ofertaId: string };
const escrita = (f: FormularioPeticion) => JSON.stringify(cuerpoPeticion(f));

function Abierta({ peticion: p, onCerrar, onCambio, onRepetir }: { peticion: PeticionOferta; onCerrar: () => void; onCambio: (cambiada: PeticionOferta) => void; onRepetir: () => void }) {
  const toast = useToast();
  const puede = gestionaCompras();
  const abierta = peticionAbierta(p);
  const pedida = conPedidos(p);
  const edita = puede && abierta && !pedida;
  const { form, setForm, poner, setLineas, setProveedores } = useFormulario(() => formularioDePeticion(p));
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);
  const [hechos, setHechos] = useState<PedidoHecho[] | null>(null);
  const [divisaProveedor, setDivisaProveedor] = useState(EURO);
  const maestros = useMaestrosCompra(edita);
  useEffect(() => setForm(formularioDePeticion(p)), [p, setForm]);
  const guardada = useMemo(() => escrita(formularioDePeticion(p)), [p]);
  const cambiada = edita && escrita(form) !== guardada;
  const ruta = `/compras/peticiones-oferta/${p.id}`;

  const guardar = async () => {
    onCambio(await api.put<PeticionOferta>(ruta, comprobada(form)));
    toast("Petición guardada.", "ok");
  };
  const hacer = (que: "cerrar" | "reabrir" | "anular", mensaje: string) => async (cuerpo: object = {}) => {
    onCambio(await api.post<PeticionOferta>(`${ruta}/${que}`, cuerpo));
    setDialogo(null);
    toast(mensaje, "ok");
  };
  const avisando = (accion: () => Promise<unknown>) => () => void accion().catch((e: Error) => toast(e.message, "err"));
  /** Lo que se hace es con lo que hay escrito: antes se guarda. */
  const antes = async (siguiente: () => unknown) => { if (cambiada) await guardar(); await siguiente(); };
  const imprimir = (consulta = "") => antes(() => descargarListado(`${ruta}/pdf${consulta}`, `Peticion-${p.numero.replace(/\//g, "-")}.pdf`));
  const conOferta = async (accion: AccionOferta, o: Oferta) => {
    if (accion === "imprimir") { await imprimir(`?proveedor=${o.id}`); return; }
    if (accion === "registrar") setDivisaProveedor(o.proveedorId ? (await api.get<Proveedor>(`/proveedores/${o.proveedorId}`).catch(() => null))?.divisa || EURO : EURO);
    await antes(() => setDialogo({ accion, ofertaId: o.id }));
  };

  const situacion = SITUACIONES_PETICION[p.situacion];
  const recibidas = ofertasRecibidas(p).length;
  const sinAdjudicar = p.lineas.some((l) => l.pendiente > 0);
  const deOferta = dialogo !== null && typeof dialogo === "object" ? dialogo : null;
  const oferta = deOferta && p.ofertas.find((o) => o.id === deOferta.ofertaId);
  const datos: [string, ReactNode][] = [
    ["Fecha", fecha(p.fecha)],
    ...(edita ? [] : [
      ["Asunto", p.asunto], ["Fecha límite de las ofertas", p.fechaLimite && fecha(p.fechaLimite)], ["Fecha necesaria", p.fechaNecesaria && fecha(p.fechaNecesaria)], ["Comprador", p.comprador], ["Almacén de entrega", p.almacen],
      ["Dirección de entrega", p.direccionEntrega], ["Centro de coste", p.centroCoste],
    ] as [string, ReactNode][]),
  ];

  return (
    <>
      <Ficha titulo={`Petición de oferta ${p.numero}`} sigueAbierta soloLectura={!edita} onCerrar={onCerrar} onGuardar={guardar} inicial={recibidas > 0 && sinAdjudicar ? "comparativa" : undefined}
        principal={edita && p.ofertas.length > 0 && p.situacion === "Borrador" ? { texto: "Enviar", onHacer: () => antes(() => setDialogo("enviar")) } : undefined}
        subtitulo={<><span>{fecha(p.fecha)}</span><span className={`pill ${situacion?.clase ?? ""}`}>{situacion?.nombre ?? p.situacion}</span>{p.vencida && <span className="pill err">Fuera de plazo</span>}{p.asunto && <span>{p.asunto}</span>}</>}
        acciones={
          <>
            {puede && !pedida && p.situacion !== "Anulada" && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("anular")}>Anular</button>}
            {puede && abierta && sinAdjudicar && p.situacion !== "Borrador" && <button type="button" className="btn small terciario" onClick={() => setDialogo("cerrar")}>Cerrar petición</button>}
            {puede && p.situacion === "Cerrada" && <button type="button" className="btn small terciario" onClick={avisando(() => hacer("reabrir", "Petición reabierta.")())}>Reabrir</button>}
            {puede && <button type="button" className="btn small terciario" onClick={onRepetir}>Repetir</button>}
            {puede && abierta && p.ofertas.length > 0 && <button type="button" className="btn small terciario" onClick={avisando(() => antes(() => setDialogo("registrar-envio")))}>Registrar envío</button>}
            {puede && abierta && p.ofertas.length > 0 && p.situacion !== "Borrador" && <button type="button" className="btn small terciario" onClick={avisando(() => antes(() => setDialogo("enviar")))}>Enviar</button>}
            {recibidas > 0 && <button type="button" className="btn small terciario" onClick={avisando(() => descargarListado(`${ruta}/comparativa`, `Comparativa-${p.numero.replace(/\//g, "-")}.pdf`))}>Imprimir comparativa</button>}
            <button type="button" className="btn small secondary" onClick={avisando(() => imprimir())}>Imprimir</button>
            <OtrosDisenos tipo="PeticionOferta" onElegir={(diseno) => avisando(() => imprimir(`?diseno=${diseno}`))()} />
          </>
        }
        pestanas={[
          {
            id: "peticion", titulo: "Petición",
            contenido: (
              <>
                {p.situacion === "Anulada" && <p className="aviso error" role="note">Anulada{p.motivo && `: ${p.motivo}`}.</p>}
                {p.situacion === "Cerrada" && <p className="aviso" role="note">Cerrada{p.motivo && `: ${p.motivo}`}.</p>}
                <DatosDocumento datos={datos} />
                {edita && <Cabecera form={form} poner={poner} de={p} />}
                <h3 className="seccion-ficha">Líneas</h3>
                {edita ? <LineasSolicitud enPeticion lineas={form.lineas} onCambio={setLineas} fecha={p.fecha} /> : <LineasPeticion lineas={p.lineas} abierta={abierta} />}
              </>
            ),
          },
          {
            id: "proveedores", titulo: enParentesis("Proveedores", form.proveedores.length),
            contenido: <ProveedoresPeticion proveedores={form.proveedores} articulos={articulosDe(form)} onCambio={edita ? setProveedores : undefined} ofertas={p.ofertas} puede={puede && abierta} onAccion={(accion, o) => avisando(() => conOferta(accion, o))()} />,
          },
          ...(recibidas > 0 ? [{
            id: "comparativa", titulo: enParentesis("Comparativa", recibidas),
            contenido: cambiada ? <p className="aviso" role="note">Con cambios sin guardar. Guarda la petición para comparar las ofertas.</p> : <ComparativaOfertas key={p.modificadoEn} peticion={p} puede={puede && abierta} onAdjudicada={setHechos} />,
          }] : []),
          {
            id: "notas", titulo: "Notas",
            contenido: edita ? <CamposNotas form={form} poner={poner} salen="en la petición" />
              : p.observaciones || p.notasInternas ? <DatosDocumento datos={[["Observaciones en la petición", p.observaciones], ["Notas internas", p.notasInternas]]} /> : <p className="vacio-ficha">Sin notas.</p>,
          },
        ]} />
      {(dialogo === "enviar" || dialogo === "registrar-envio") && <EnviarPeticion peticion={p} registrar={dialogo === "registrar-envio"} onHecha={onCambio} onCerrar={() => setDialogo(null)} />}
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular ${p.numero}`} textoAceptar="Anular" onAceptar={(motivo) => hacer("anular", "Petición anulada.")({ motivo })} onCancelar={() => setDialogo(null)}>La petición conserva su número.</DialogoMotivo>
      )}
      {dialogo === "cerrar" && (
        <DialogoMotivo titulo={`Cerrar ${p.numero}`} textoAceptar="Cerrar petición" onAceptar={(motivo) => hacer("cerrar", "Petición cerrada.")({ motivo })} onCancelar={() => setDialogo(null)}>Las líneas sin adjudicar quedan sin pedir. Se puede reabrir.</DialogoMotivo>
      )}
      {oferta && deOferta?.accion === "registrar" && (
        <RegistrarOferta peticion={p} oferta={oferta} divisas={maestros.divisas} formasPago={maestros.formasPago} divisaProveedor={divisaProveedor} onCambio={onCambio} onCerrar={() => setDialogo(null)}
          onHecha={(cambio) => { onCambio(cambio); setDialogo(null); toast(`Oferta de ${oferta.proveedor} registrada.`, "ok"); }} />
      )}
      {oferta && deOferta?.accion === "ver" && <ConsultarOferta peticion={p} oferta={oferta} puede={puede} onCambio={onCambio} onCerrar={() => setDialogo(null)} />}
      {oferta && deOferta?.accion === "enviar" && (
        <EnviarDocumento que={`la petición ${p.numero}`} ruta={`${ruta}/proveedores/${oferta.id}`} de="del proveedor" onCerrar={() => setDialogo(null)} onEnviado={() => void api.get<PeticionOferta>(ruta).then(onCambio)} />
      )}
      {oferta && deOferta?.accion === "marcar" && <EnviarPeticion peticion={p} registrar solo={oferta.id} onHecha={onCambio} onCerrar={() => setDialogo(null)} />}
      {oferta && deOferta?.accion === "declinar" && (
        <DialogoMotivo titulo={`${oferta.proveedor} no presenta oferta`} textoAceptar="Aceptar" onCancelar={() => setDialogo(null)}
          onAceptar={async (motivo) => { onCambio(await api.post<PeticionOferta>(`${ruta}/proveedores/${oferta.id}/declinar`, { motivo })); setDialogo(null); }}>Se puede registrar su oferta más adelante.</DialogoMotivo>
      )}
      {oferta && deOferta?.accion === "borrar" && (
        <Confirmacion titulo={`Borrar la respuesta de ${oferta.proveedor}`} textoAceptar="Borrar respuesta" peligro onCancelar={() => setDialogo(null)}
          onAceptar={async () => { onCambio(await api.del<PeticionOferta>(`${ruta}/proveedores/${oferta.id}/oferta`)); setDialogo(null); }}>Se eliminan sus precios y sus condiciones. El proveedor vuelve a estar pendiente.</Confirmacion>
      )}
      {hechos && <PedidosHechos hechos={hechos} onCerrar={() => { setHechos(null); void api.get<PeticionOferta>(ruta).then(onCambio).catch((e: Error) => toast(e.message, "err")); }} />}
    </>
  );
}
