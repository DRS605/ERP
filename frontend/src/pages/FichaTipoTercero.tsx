import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { Confirmacion, SeccionRegistro } from "../components/BajaTercero";
import { PreciosEspeciales } from "../components/PreciosEspeciales";
import { ReferenciasDelCliente } from "../components/ReferenciasCliente";
import {
  AMBITOS_TIPO, ambitoBloqueado, cuerpoTipo, describirTerceros, enumerar, formularioTipoDe, formularioTipoVacio, LONGITUD_CODIGO, LONGITUD_NOMBRE,
  LONGITUD_OBSERVACIONES, nombreAmbito, partesTerceros, quienLoLleva, verboTerceros, type AmbitoTipo, type FormularioTipo, type TerceroDeTipo, type TipoTercero, type UsoTipoTercero,
} from "../lib/tiposTercero";

interface Props {
  /** El tipo a editar; null para darlo de alta. */
  tipo: TipoTercero | null;
  /** Todos los tipos, para elegir a cuál pasar sus clientes y proveedores. */
  tipos: TipoTercero[];
  onCerrar: () => void;
  /** Guardado o eliminado: la ficha se cierra; el tipo como quedó y el mensaje para el usuario. */
  onGuardado: (tipo: TipoTercero | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (activar, desactivar, pasar a otro tipo): hay que refrescar la lista. */
  onCambio: () => void;
  /** Pestaña con la que se abre. */
  pestana?: string;
}

/**
 * Ficha de un tipo de cliente/proveedor: código, nombre, a quién se aplica y criterio de uso; y quién lo lleva (clientes,
 * proveedores y, en cada empresa, reglas de contabilización y cargos por defecto), con el paso de sus clientes y
 * proveedores a otro tipo. Renombrarlo cambia el nombre en todo lo que lo lleva.
 */
export function FichaTipoTercero({ tipo, tipos, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [editando, setEditando] = useState<TipoTercero | null>(tipo);
  const [form, setForm] = useState<FormularioTipo>(() => (tipo ? formularioTipoDe(tipo) : formularioTipoVacio()));
  const [uso, setUso] = useState<UsoTipoTercero | null>(null);
  const [errorUso, setErrorUso] = useState("");
  const [dialogo, setDialogo] = useState<"eliminar" | "desactivar" | null>(null);
  const [ocupado, setOcupado] = useState(false);
  const [especiales, setEspeciales] = useState(0);
  const [referencias, setReferencias] = useState(0);

  const cargarUso = useCallback(() => {
    if (!editando) return;
    api.get<UsoTipoTercero>(`/tipos-tercero/${editando.id}/uso`)
      .then((u) => setUso(u ?? { clientes: [], proveedores: [], otros: [] }))
      .catch((e: Error) => setErrorUso(e.message));
  }, [editando]);
  useEffect(cargarUso, [cargarUso]);
  // Sus precios especiales también son un uso: al cambiar cuántos hay se vuelve a leer.
  const contarPrecios = useCallback((n: number) => { setEspeciales(n); cargarUso(); }, [cargarUso]);
  const contarReferencias = useCallback((n: number) => { setReferencias(n); cargarUso(); }, [cargarUso]);

  const set = <K extends keyof FormularioTipo>(campo: K, valor: FormularioTipo[K]) => setForm((f) => ({ ...f, [campo]: valor }));

  async function guardar() {
    let datos: ReturnType<typeof cuerpoTipo>;
    try {
      datos = cuerpoTipo(form);
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "Revisa los datos.", "datos");
    }
    try {
      const guardado = editando ? await api.put<TipoTercero>(`/tipos-tercero/${editando.id}`, datos) : await api.post<TipoTercero>("/tipos-tercero", datos);
      const renombrado = editando && editando.nombre !== datos.nombre;
      onGuardado(guardado ?? editando ?? undefined, editando ? (renombrado ? `Tipo renombrado a «${datos.nombre}» en todo lo que lo lleva.` : "Tipo guardado.") : "Tipo dado de alta.");
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", "datos");
    }
  }

  /** Activa o desactiva el tipo tal como está guardado (sin los cambios sin guardar del formulario). */
  async function cambiarEstado(activo: boolean) {
    if (!editando) return;
    setOcupado(true);
    try {
      const actualizado = await api.put<TipoTercero>(`/tipos-tercero/${editando.id}`, { activo });
      if (actualizado) setEditando(actualizado);
      setForm((f) => ({ ...f, activo }));
      setDialogo(null);
      onCambio();
    } finally {
      setOcupado(false);
    }
  }

  async function eliminar() {
    if (!editando) return;
    await api.del(`/tipos-tercero/${editando.id}`);
    setDialogo(null);
    onGuardado(undefined, `Tipo «${editando.nombre}» eliminado.`);
  }

  /** Tras pasar sus terceros a otro tipo: el uso y las cuentas cambian. */
  async function trasTraspaso() {
    if (!editando) return;
    const actualizado = await api.get<TipoTercero>(`/tipos-tercero/${editando.id}`);
    if (actualizado) setEditando(actualizado);
    cargarUso();
    onCambio();
  }

  const terceros = editando ? describirTerceros(editando.clientes, editando.proveedores) : "";
  // Todo lo que lo lleva o lo usa, para los avisos: «2 clientes, 1 proveedor y 1 regla de contabilización de ventas (Empresa)».
  const dondeSeUsa = enumerar([...(editando ? partesTerceros(editando.clientes, editando.proveedores) : []), ...(uso?.otros ?? []).map((o) => `${o.cantidad} ${o.descripcion} (${o.empresa})`)]);
  const enUso = !!editando && (editando.clientes + editando.proveedores > 0 || (uso?.otros.length ?? 0) > 0);
  const totalUso = uso ? uso.clientes.length + uso.proveedores.length + uso.otros.reduce((s, o) => s + o.cantidad, 0) : 0;
  const renombra = !!editando && form.nombre.trim() !== "" && form.nombre.trim() !== editando.nombre;

  const titulo = editando ? editando.nombre : "Nuevo tipo de cliente/proveedor";
  const subtitulo = editando ? (
    <>
      {editando.codigo && <span className="mono">{editando.codigo}</span>}
      <span>{editando.codigo ? "· " : ""}{nombreAmbito(editando.ambito)}</span>
      {terceros && <span>· {quienLoLleva(editando.clientes, editando.proveedores)}</span>}
      {!editando.activo && <span className="pill err">Desactivado</span>}
    </>
  ) : undefined;

  const acciones = editando ? (
    <>
      {editando.activo ? (
        <button type="button" className="btn small terciario" onClick={() => setDialogo("desactivar")}>Desactivar</button>
      ) : (
        <button type="button" className="btn small terciario" onClick={() => void cambiarEstado(true)} disabled={ocupado}>
          {ocupado ? "Activando…" : "Activar"}
        </button>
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
          <Campo etiqueta="Código" id="tt_codigo" ancho={1}>
            <input id="tt_codigo" className="mono" maxLength={LONGITUD_CODIGO} value={form.codigo} onChange={(e) => set("codigo", e.target.value)} />
          </Campo>
          <Campo etiqueta="Nombre" id="tt_nombre" ancho={3} obligatorio>
            <input id="tt_nombre" maxLength={LONGITUD_NOMBRE} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
          </Campo>
          <Campo etiqueta="Se aplica a" id="tt_ambito" ancho={2}>
            <select id="tt_ambito" value={form.ambito} onChange={(e) => set("ambito", e.target.value as AmbitoTipo)}>
              {AMBITOS_TIPO.map((a) => {
                const motivo = editando ? ambitoBloqueado(editando, a.valor, uso) : null;
                return (
                  <option key={a.valor} value={a.valor} disabled={!!motivo && a.valor !== editando?.ambito} title={motivo ?? undefined}>
                    {a.etiqueta}
                  </option>
                );
              })}
            </select>
          </Campo>
          {renombra && dondeSeUsa && (
            <div className="campo ancho-6">
              <p className="aviso nota-fila" role="status">
                Al guardar, «{form.nombre.trim()}» sustituye a «{editando!.nombre}» en todas las empresas del grupo: en {dondeSeUsa}.
              </p>
            </div>
          )}
          <Campo etiqueta="Criterio de uso" id="tt_obs" ancho={6}>
            <textarea id="tt_obs" rows={4} maxLength={LONGITUD_OBSERVACIONES} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          {editando && <SeccionRegistro tercero={editando} prefijo="tt" />}
        </div>
      ),
    },
    ...(editando && editando.ambito !== "Proveedor" && sesion.tienePermiso("producto.leer")
      ? [{ id: "precios", titulo: `Precios${especiales ? ` (${especiales})` : ""}`, contenido: <PreciosEspeciales dueno={{ tipoClienteId: editando.id }} onContar={contarPrecios} /> },
        { id: "referencias", titulo: `Referencias${referencias ? ` (${referencias})` : ""}`, contenido: <ReferenciasDelCliente dueno={{ tipoClienteId: editando.id }} onContar={contarReferencias} /> }]
      : []),
    ...(editando
      ? [{
          id: "uso",
          titulo: `Uso${totalUso ? ` (${totalUso})` : ""}`,
          contenido: (
            <PestanaUsoTipo tipo={editando} tipos={tipos} uso={uso} error={errorUso} onTraspaso={trasTraspaso} />
          ),
        }]
      : []),
  ];

  return (
    <>
      <Ficha titulo={titulo} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} acciones={acciones}
        inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {dialogo === "desactivar" && editando && (
        <Confirmacion titulo={`Desactivar «${editando.nombre}»`} textoAceptar="Desactivar" onAceptar={() => cambiarEstado(false)} onCancelar={() => setDialogo(null)}>
          Deja de ofrecerse al clasificar clientes y proveedores.
          {terceros ? ` Quien ya lo lleva (${terceros}) lo conserva y se puede seguir editando.` : ""} Las reglas de contabilización, los
          cargos por defecto, los precios especiales y las referencias de artículo que lo usan siguen aplicándose.
        </Confirmacion>
      )}
      {dialogo === "eliminar" && editando && (
        enUso ? (
          <Confirmacion titulo={`No se puede eliminar «${editando.nombre}»`} onCancelar={() => setDialogo(null)}>
            Está en uso por {dondeSeUsa}.
            Desactívalo para que no se asigne a nadie más, o pasa antes sus clientes y proveedores a otro tipo en la pestaña Uso.
          </Confirmacion>
        ) : (
          <Confirmacion titulo={`Eliminar «${editando.nombre}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setDialogo(null)}>
            Ningún cliente, proveedor, regla, cargo por defecto ni precio especial lo lleva. Se elimina del todo.
          </Confirmacion>
        )
      )}
    </>
  );
}

interface PestanaUsoProps {
  tipo: TipoTercero;
  tipos: TipoTercero[];
  uso: UsoTipoTercero | null;
  error: string;
  onTraspaso: () => Promise<void>;
}

/** Quién lleva el tipo y el paso de sus clientes y proveedores a otro tipo (o a ninguno). */
function PestanaUsoTipo({ tipo, tipos, uso, error, onTraspaso }: PestanaUsoProps) {
  const [destino, setDestino] = useState("");
  const [confirmar, setConfirmar] = useState(false);
  const [hecho, setHecho] = useState("");
  const puedeTraspasar = sesion.tienePermiso("empresa.ajustes");

  const hayClientes = (uso?.clientes.length ?? 0) > 0;
  const hayProveedores = (uso?.proveedores.length ?? 0) > 0;
  // Solo los tipos activos que valen para todos los que se pasan.
  const destinos = useMemo(
    () => tipos.filter((t) => t.id !== tipo.id && t.activo
      && (!hayClientes || t.ambito !== "Proveedor") && (!hayProveedores || t.ambito !== "Cliente")),
    [tipos, tipo.id, hayClientes, hayProveedores],
  );
  const nombreDestino = destinos.find((t) => t.id === destino)?.nombre;

  async function traspasar() {
    const r = await api.post<{ clientes: number; proveedores: number }>(`/tipos-tercero/${tipo.id}/traspasar`, { destinoId: destino || null });
    setConfirmar(false);
    const c = r?.clientes ?? 0, p = r?.proveedores ?? 0;
    const quienes = describirTerceros(c, p) || "Ningún tercero";
    setHecho(`${quienes} ${destino ? `${verboTerceros(c, p, "pasa", "pasan")} a «${nombreDestino}»` : verboTerceros(c, p, "se queda sin tipo", "se quedan sin tipo")}.`);
    setDestino("");
    await onTraspaso();
  }

  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!uso) return <p className="muted">Cargando…</p>;
  const vacio = !hayClientes && !hayProveedores && uso.otros.length === 0;
  return (
    <>
      {hecho && <div className="aviso" role="status">{hecho}</div>}
      {vacio ? (
        <p className="vacio-ficha">Ningún cliente, proveedor, regla de contabilización ni cargo por defecto lleva este tipo.</p>
      ) : (
        <>
          {hayClientes && <TablaTerceros titulo="Clientes" lista={uso.clientes} />}
          {hayProveedores && <TablaTerceros titulo="Proveedores y acreedores" lista={uso.proveedores} proveedores />}
          {uso.otros.length > 0 && (
            <>
              <h3 className="seccion-ficha">Reglas, cargos y precios que lo usan</h3>
              <table className="tabla-ficha" aria-label="Reglas, cargos y precios que lo usan">
                <thead>
                  <tr><th>Qué</th><th>Empresa</th><th className="num">Cuántos</th></tr>
                </thead>
                <tbody>
                  {uso.otros.map((o) => (
                    <tr key={`${o.origen}-${o.empresa}`}>
                      <td>{o.descripcion.charAt(0).toUpperCase() + o.descripcion.slice(1)}</td>
                      <td>{o.empresa.charAt(0).toUpperCase() + o.empresa.slice(1)}</td>
                      <td className="num">{o.cantidad}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </>
          )}
          {puedeTraspasar && (hayClientes || hayProveedores) && (
            <div className="pie-lista">
              <label htmlFor="tt_destino">Pasar sus clientes y proveedores a</label>
              <select id="tt_destino" value={destino} onChange={(e) => setDestino(e.target.value)}>
                <option value="">Sin tipo</option>
                {destinos.map((t) => (
                  <option key={t.id} value={t.id}>{t.codigo ? `${t.codigo} · ${t.nombre}` : t.nombre}</option>
                ))}
              </select>
              <button type="button" className="btn small secondary" onClick={() => { setHecho(""); setConfirmar(true); }}>Pasar</button>
            </div>
          )}
        </>
      )}
      {confirmar && (
        <Confirmacion titulo="Pasar clientes y proveedores" textoAceptar="Pasar" onAceptar={traspasar} onCancelar={() => setConfirmar(false)}>
          {describirTerceros(uso.clientes.length, uso.proveedores.length)}{" "}
          {destino
            ? `${verboTerceros(uso.clientes.length, uso.proveedores.length, "pasará", "pasarán")} a «${nombreDestino}»`
            : verboTerceros(uso.clientes.length, uso.proveedores.length, "se quedará sin tipo", "se quedarán sin tipo")}.
          {uso.otros.length > 0 ? " Las reglas de contabilización y los cargos por defecto no cambian: revísalos en cada empresa." : ""}
        </Confirmacion>
      )}
    </>
  );
}

function TablaTerceros({ titulo, lista, proveedores }: { titulo: string; lista: TerceroDeTipo[]; proveedores?: boolean }) {
  return (
    <>
      <h3 className="seccion-ficha">{titulo}</h3>
      <table className="tabla-ficha" aria-label={titulo}>
        <thead>
          <tr>
            <th>Código</th>
            <th>Nombre</th>
            <th>NIF</th>
            {proveedores && <th>Clase</th>}
            <th>Estado</th>
          </tr>
        </thead>
        <tbody>
          {lista.map((t) => (
            <tr key={t.id}>
              <td className="mono">{t.codigo ?? "—"}</td>
              <td>{t.nombre}</td>
              <td className="mono">{t.nifFiscal ?? "—"}</td>
              {proveedores && <td>{t.esAcreedor ? "Acreedor" : "Proveedor"}</td>}
              <td>{t.activo ? "Activo" : <span className="pill err">De baja</span>}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}
