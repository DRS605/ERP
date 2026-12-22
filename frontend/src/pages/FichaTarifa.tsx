import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { Confirmacion, SeccionRegistro } from "../components/BajaTercero";
import { ClientesDeTarifa } from "../components/ClientesDeTarifa";
import { HistoricoPrecios, TablaPrecios } from "../components/TablaPrecios";
import { cuerpoTarifa, formularioTarifaDe, formularioTarifaVacio, sinAplicar, vigencia, type ClienteDeTarifa, type FormularioTarifa, type LineaPrecios, type Tarifa } from "../lib/tarifas";

interface Props {
  /** La tarifa a editar; null para darla de alta. */
  tarifa: Tarifa | null;
  onCerrar: () => void;
  /** Guardada o eliminada: la ficha se cierra; la tarifa como quedó y el mensaje para el usuario. */
  onGuardado: (tarifa: Tarifa | undefined, mensaje: string) => void;
  /** Recién dada de alta o copiada: se abre para poner sus precios. */
  onCreada: (tarifa: Tarifa, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (precios, baja): hay que refrescar la lista. */
  onCambio: () => void;
  onAbrirArticulo?: (id: string) => void;
  onAbrirCliente?: (id: string) => void;
  /** Pestaña con la que se abre. */
  pestana?: string;
}

/**
 * Ficha de una tarifa de venta: cuándo vale, en qué divisa y si lleva el IVA; los precios de sus artículos, de sus familias o
 * de todos; los clientes que la tienen y los cambios que ha habido. Los precios se guardan al aceptar cada uno.
 */
export function FichaTarifa({ tarifa, onCerrar, onGuardado, onCreada, onCambio, onAbrirArticulo, onAbrirCliente, pestana }: Props) {
  const [editando, setEditando] = useState<Tarifa | null>(tarifa);
  const [form, setForm] = useState<FormularioTarifa>(() => (tarifa ? formularioTarifaDe(tarifa) : formularioTarifaVacio()));
  const [divisas, setDivisas] = useState<{ codigo: string; nombre: string }[]>([]);
  const [lineas, setLineas] = useState<LineaPrecios[] | null>(null);
  const [errorLineas, setErrorLineas] = useState("");
  const [clientes, setClientes] = useState<ClienteDeTarifa[] | null>(null);
  const [errorClientes, setErrorClientes] = useState("");
  const [versiones, setVersiones] = useState(0);
  const [dialogo, setDialogo] = useState<"eliminar" | "baja" | "copiar" | null>(null);
  const [copia, setCopia] = useState({ nombre: "", codigo: "" });
  const puedeEditar = sesion.tienePermiso("producto.gestionar");
  const empresa = sesion.empresa;
  const ir = useIr();

  const id = editando?.id;
  const cargarLineas = useCallback(() => {
    if (!id) return;
    api.get<LineaPrecios[]>(`/tarifas/${id}/precios`).then((l) => { setLineas(l ?? []); setErrorLineas(""); }).catch((e: Error) => setErrorLineas(e.message));
  }, [id]);
  useEffect(cargarLineas, [cargarLineas]);
  const cargarClientes = useCallback(() => {
    if (!id) return;
    api.get<ClienteDeTarifa[]>(`/tarifas/${id}/clientes`).then((l) => { setClientes(l ?? []); setErrorClientes(""); }).catch((e: Error) => setErrorClientes(e.message));
  }, [id]);
  useEffect(cargarClientes, [cargarClientes]);
  useEffect(() => {
    api.get<{ codigo: string; nombre: string }[]>("/divisas").then((l) => setDivisas(Array.isArray(l) ? l : [])).catch(() => setDivisas([]));
  }, []);

  const set = <K extends keyof FormularioTarifa>(campo: K, valor: FormularioTarifa[K]) => setForm((f) => ({ ...f, [campo]: valor }));

  function datos(activa: boolean) {
    try {
      // La que es solo de una empresa lo sigue siendo de la misma.
      return cuerpoTarifa(form, activa, editando?.empresaId ?? empresa?.id ?? null);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "Revisa los datos.", "datos");
    }
  }

  async function guardar() {
    const cuerpo = datos(editando?.activa ?? true);
    try {
      if (editando) {
        const guardada = await api.put<Tarifa>(`/tarifas/${editando.id}`, cuerpo);
        onGuardado(guardada ?? editando, "Tarifa guardada.");
        return;
      }
      const creada = await api.post<Tarifa>("/tarifas", cuerpo);
      if (creada) onCreada(creada, `Tarifa «${creada.nombre}» dada de alta. Pon sus precios.`);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", "datos");
    }
  }

  /** Baja o alta, con los datos que ya estaban guardados: lo que se esté escribiendo no se guarda. */
  async function cambiarEstado(activa: boolean) {
    if (!editando) return;
    const quedo = await api.put<Tarifa>(`/tarifas/${editando.id}`, cuerpoTarifa(formularioTarifaDe(editando), activa, editando.empresaId));
    if (quedo) {
      setEditando(quedo);
      if (quedo.esDefecto !== editando.esDefecto) set("esDefecto", quedo.esDefecto);
    }
    setDialogo(null);
    onCambio();
  }

  async function copiar() {
    if (!editando) return;
    if (!copia.nombre.trim()) throw new Error("Escribe el nombre de la tarifa nueva.");
    const nueva = await api.post<Tarifa>(`/tarifas/${editando.id}/copia`, { nombre: copia.nombre.trim(), codigo: copia.codigo.trim() || null });
    setDialogo(null);
    if (nueva) onCreada(nueva, `Tarifa «${nueva.nombre}» creada con los precios de «${editando.nombre}».`);
  }

  async function eliminar() {
    if (!editando) return;
    await api.del(`/tarifas/${editando.id}`);
    setDialogo(null);
    onGuardado(undefined, `Tarifa «${editando.nombre}» eliminada.`);
  }

  const conPrecios = (lineas?.length ?? editando?.numeroLineas ?? 0) > 0;
  const cambiaSentido = editando && conPrecios && (form.divisa !== editando.divisa || form.preciosConIva !== editando.preciosConIva);
  const motivo = editando ? sinAplicar(editando) : "";
  const cuantos = (n: number | undefined) => (n ? ` (${n})` : "");

  const subtitulo = editando ? (
    <>
      {editando.codigo && <span className="mono">{editando.codigo}</span>}
      <span>{editando.codigo && "· "}{editando.divisa}, {editando.preciosConIva ? "con IVA" : "sin IVA"}</span>
      {vigencia(editando) && <span>· {vigencia(editando)}</span>}
      {editando.esDefecto && <span className="pill ok">Por defecto</span>}
      {motivo && <span className={`pill ${editando.activa ? "warn" : "err"}`}>{motivo}</span>}
    </>
  ) : undefined;

  const acciones = editando && puedeEditar ? (
    <>
      <button type="button" className="btn small terciario" onClick={() => { setCopia({ nombre: "", codigo: "" }); setDialogo("copiar"); }}>Copiar en otra</button>
      {editando.activa ? (
        <button type="button" className="btn small terciario" onClick={() => setDialogo("baja")}>Dar de baja</button>
      ) : (
        <button type="button" className="btn small terciario" onClick={() => void cambiarEstado(true)}>Reactivar</button>
      )}
      <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("eliminar")}>Eliminar</button>
    </>
  ) : undefined;

  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Código" id="tv_codigo" ancho={1}>
            <input id="tv_codigo" className="mono" maxLength={20} value={form.codigo} onChange={(e) => set("codigo", e.target.value)} />
          </Campo>
          <Campo etiqueta="Nombre" id="tv_nombre" ancho={3} obligatorio>
            <input id="tv_nombre" maxLength={120} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
          </Campo>
          <Campo etiqueta="La usan" id="tv_empresa" ancho={2}>
            <select id="tv_empresa" value={form.soloEstaEmpresa ? "una" : "todas"} onChange={(e) => set("soloEstaEmpresa", e.target.value === "una")}>
              <option value="todas">Todas las empresas del grupo</option>
              <option value="una">Solo {empresa?.razonSocial ?? "esta empresa"}</option>
            </select>
          </Campo>
          <Campo etiqueta="Descripción" id="tv_descripcion" ancho={6}>
            <input id="tv_descripcion" maxLength={400} value={form.descripcion} onChange={(e) => set("descripcion", e.target.value)} />
          </Campo>
          <h3 className="seccion-ficha">Cuándo se aplica</h3>
          <Campo etiqueta="Desde" id="tv_desde" ancho={2}>
            <input id="tv_desde" type="date" value={form.fechaInicio} onChange={(e) => set("fechaInicio", e.target.value)} />
          </Campo>
          <Campo etiqueta="Hasta" id="tv_hasta" ancho={2}>
            <input id="tv_hasta" type="date" value={form.fechaFin} onChange={(e) => set("fechaFin", e.target.value)} />
          </Campo>
          <div className="campo ancho-6 campo-casilla">
            <label className="casilla" htmlFor="tv_defecto">
              <input id="tv_defecto" type="checkbox" checked={form.esDefecto} onChange={(e) => set("esDefecto", e.target.checked)} />
              Tarifa por defecto: se aplica a los clientes que no tienen otra
            </label>
          </div>
          <h3 className="seccion-ficha">Sus precios</h3>
          <Campo etiqueta="Divisa" id="tv_divisa" ancho={2}>
            <select id="tv_divisa" value={form.divisa} onChange={(e) => set("divisa", e.target.value)}>
              {!divisas.some((d) => d.codigo === form.divisa) && <option>{form.divisa}</option>}
              {divisas.map((d) => <option key={d.codigo} value={d.codigo}>{d.codigo} · {d.nombre}</option>)}
            </select>
          </Campo>
          <Campo etiqueta="IVA" id="tv_iva" ancho={2}>
            <select id="tv_iva" value={form.preciosConIva ? "con" : "sin"} onChange={(e) => set("preciosConIva", e.target.value === "con")}>
              <option value="sin">Precios sin IVA</option>
              <option value="con">Precios con IVA incluido</option>
            </select>
          </Campo>
          <div className="campo ancho-6 campo-casilla">
            <label className="casilla" htmlFor="tv_permite">
              <input id="tv_permite" type="checkbox" checked={form.permiteCambiarPrecio} onChange={(e) => set("permiteCambiarPrecio", e.target.checked)} />
              Se puede cambiar el precio en el documento
            </label>
          </div>
          {cambiaSentido && (
            <p className="nota-campo nota-fila" role="note">
              Los precios que ya tiene no se convierten: siguen siendo los mismos números, ahora en {form.divisa} y {form.preciosConIva ? "con IVA" : "sin IVA"}.
            </p>
          )}
          {editando && <SeccionRegistro tercero={{ ...editando, activo: editando.activa }} prefijo="tv" />}
        </div>
      ),
    },
    ...(editando
      ? [
          {
            id: "precios", titulo: `Precios${cuantos(lineas?.length ?? editando.numeroLineas)}`,
            contenido: errorLineas ? <p className="ayuda-error" role="alert">{errorLineas}</p> : !lineas ? <p className="vacio-ficha">Cargando…</p> : (
              <TablaPrecios tarifa={editando} lineas={lineas} puedeEditar={puedeEditar} onAbrirArticulo={onAbrirArticulo} donde="la tarifa"
                poner={(datos) => api.put<LineaPrecios>(`/tarifas/${editando.id}/precios`, datos)} calcular={(c) => api.post(`/tarifas/${editando.id}/calcular`, c)}
                importar={(fichero) => api.post(`/tarifas/${editando.id}/importar`, fichero)} exportarComo={`tarifa-${editando.codigo ?? editando.nombre}`}
                vacio="No tiene precios: se vende al de la ficha de cada artículo." onGuardado={() => { cargarLineas(); setVersiones((v) => v + 1); onCambio(); }}>
                {ir && editando.activa && <button type="button" className="btn small secondary" onClick={() => ir(`/precios-venta?tarifa=${editando.id}`)}>Lista de precios</button>}
              </TablaPrecios>
            ),
          },
          { id: "clientes", titulo: `Clientes${cuantos(clientes?.length)}`, contenido: <ClientesDeTarifa tarifa={editando} clientes={clientes} error={errorClientes} onAbrir={onAbrirCliente} onCambio={() => { cargarClientes(); onCambio(); }} /> },
          { id: "historico", titulo: "Histórico", contenido: <HistoricoPrecios key={versiones} tarifa={editando} exportarComo={`historico-tarifa-${editando.codigo ?? editando.nombre}`} informe={`tarifa=${editando.id}`} /> },
        ]
      : []),
  ];

  return (
    <>
      <Ficha titulo={editando ? editando.nombre : "Nueva tarifa de venta"} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar}
        acciones={acciones} soloLectura={!puedeEditar} inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {dialogo === "copiar" && editando && (
        <Confirmacion titulo={`Copiar «${editando.nombre}» en otra tarifa`} textoAceptar="Copiar" onAceptar={copiar} onCancelar={() => setDialogo(null)}>
          <span className="campo">
            <label htmlFor="tv_copia_nombre">Nombre de la nueva</label>
            <input id="tv_copia_nombre" maxLength={120} value={copia.nombre} onChange={(e) => setCopia((c) => ({ ...c, nombre: e.target.value }))} />
          </span>
          <span className="campo">
            <label htmlFor="tv_copia_codigo">Código</label>
            <input id="tv_copia_codigo" className="mono" maxLength={20} value={copia.codigo} onChange={(e) => setCopia((c) => ({ ...c, codigo: e.target.value }))} />
          </span>
          Lleva los mismos datos y los precios que aún valen. Los clientes se quedan en la que tienen.
        </Confirmacion>
      )}
      {dialogo === "baja" && editando && (
        <Confirmacion titulo={`Dar de baja «${editando.nombre}»`} textoAceptar="Dar de baja" onAceptar={() => cambiarEstado(false)} onCancelar={() => setDialogo(null)}>
          Deja de aplicarse desde ahora. {clientes?.length ? `Sus ${clientes.length === 1 ? "cliente pasa" : `${clientes.length} clientes pasan`} a la tarifa por defecto o al precio de la ficha. ` : ""}
          Los documentos hechos no cambian.
        </Confirmacion>
      )}
      {dialogo === "eliminar" && editando && (
        clientes?.length ? (
          <Confirmacion titulo={`No se puede eliminar «${editando.nombre}»`} onCancelar={() => setDialogo(null)}>
            La {clientes.length === 1 ? "tiene 1 cliente" : `tienen ${clientes.length} clientes`}. Ponles otra o dala de baja para que no se aplique.
          </Confirmacion>
        ) : (
          <Confirmacion titulo={`Eliminar «${editando.nombre}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setDialogo(null)}>
            Se eliminan también sus precios y su histórico.
          </Confirmacion>
        )
      )}
    </>
  );
}
