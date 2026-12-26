import { useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { BuscadorProveedor } from "../components/BuscadorProveedor";
import { Elegir } from "../components/CargosDocumento";
import { Enlace } from "../components/Enlace";
import { ExtractoDeCuenta } from "../components/ExtractoDeCuenta";
import { Campo, ErrorFicha, Ficha } from "../components/Ficha";
import { Modal } from "../components/Modal";
import { api } from "../lib/cliente";
import { CONDICIONES, cuerpoCuenta, formularioCuenta, nombreTipoCuenta, pestanaDelError, RUTA_CUENTAS, TIPOS_CUENTA, type CampoCondicion, type CuentaBancaria, type FormatoConfirming, type VersionSepa } from "../lib/cuentasBancarias";
import { eur, fechaHora } from "../lib/format";
import { formatearIban } from "../lib/iban";
import { ApiError } from "../lib/api";
import { useToast } from "../lib/toast";

interface Props {
  /** Null: una nueva. */
  cuenta: CuentaBancaria | null;
  /** El código que se propone para una nueva. */
  siguienteCodigo: string;
  pestana?: string;
  onCerrar: () => void;
  onGuardado: (mensaje: string) => void;
  /** Ha cambiado su estado o su saldo sin cerrar la ficha. */
  onCambio: () => void;
}

/** Ficha de una cuenta bancaria de la empresa: datos y contabilidad, condiciones pactadas y contacto con la entidad. */
export function FichaCuentaBancaria({ cuenta, siguienteCodigo, pestana, onCerrar, onGuardado, onCambio }: Props) {
  const toast = useToast();
  const [actual, setActual] = useState(cuenta);
  const [form, setForm] = useState(() => formularioCuenta(cuenta));
  const [dialogo, setDialogo] = useState<"saldo" | "baja" | "eliminar" | "en-uso" | null>(null);
  const [uso, setUso] = useState("");
  const [saldo, setSaldo] = useState("");
  const poner = <K extends keyof typeof form>(campo: K, valor: (typeof form)[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const escribir = (campo: "codigo" | "alias" | "iban" | "bic" | "banco" | "subcuenta" | "identificadorAcreedor" | "sufijoOrdenante" | "contratoConfirming" | "oficina" | "gestor" | "telefono" | "email" | "observaciones" | "saldoInicial" | "fechaSaldoInicial") =>
    (e: { target: { value: string } }) => poner(campo, e.target.value);
  const condicion = (campo: CampoCondicion, valor: string) => setForm((f) => ({ ...f, condiciones: { ...f.condiciones, [campo]: valor } }));

  async function guardar() {
    if (!form.alias.trim() || !form.iban.trim()) throw new ErrorFicha("Indica el alias y el IBAN.", "datos");
    try {
      if (actual) await api.put(`${RUTA_CUENTAS}/${actual.id}`, cuerpoCuenta(form));
      else await api.post(RUTA_CUENTAS, cuerpoCuenta(form));
    } catch (e) {
      throw new ErrorFicha(e instanceof Error ? e.message : "No se pudo guardar.", pestanaDelError(e instanceof ApiError ? e.codigo : undefined));
    }
    onGuardado(actual ? "Cuenta guardada." : `Cuenta «${form.alias.trim()}» dada de alta.`);
  }

  async function ya(accion: () => Promise<unknown>, mensaje: string) {
    try {
      await accion();
      setActual(await api.get<CuentaBancaria>(`${RUTA_CUENTAS}/${actual!.id}`));
      setDialogo(null);
      onCambio();
      toast(mensaje, "ok");
    } catch (e) {
      setDialogo(null);
      toast(e instanceof Error ? e.message : "No se ha podido.", "err");
    }
  }

  async function eliminar() {
    try {
      await api.del(`${RUTA_CUENTAS}/${actual!.id}`);
    } catch (e) {
      if (e instanceof ApiError && e.codigo === "cuenta.en_uso") {
        setUso(e.message);
        setDialogo("en-uso");
        return;
      }
      throw e;
    }
    onGuardado(`Cuenta «${actual!.alias}» eliminada.`);
  }

  const pestanas = [
    {
      id: "datos", titulo: "Datos",
      contenido: (
        <>
          <div className="rejilla">
            <Campo etiqueta="Código" id="cb_codigo" ancho={1}><input id="cb_codigo" className="mono" maxLength={20} placeholder={siguienteCodigo} value={form.codigo} onChange={escribir("codigo")} /></Campo>
            <Campo etiqueta="Alias" id="cb_alias" ancho={3} obligatorio><input id="cb_alias" maxLength={80} value={form.alias} onChange={escribir("alias")} /></Campo>
            <Campo etiqueta="Tipo" id="cb_tipo"><Elegir id="cb_tipo" valor={form.tipo} opciones={TIPOS_CUENTA} onCambio={(v) => poner("tipo", v)} /></Campo>
            <Campo etiqueta="IBAN" id="cb_iban" ancho={3} obligatorio><input id="cb_iban" className="mono" value={form.iban} onChange={escribir("iban")} onBlur={() => poner("iban", formatearIban(form.iban))} /></Campo>
            <Campo etiqueta="BIC" id="cb_bic" ancho={1}><input id="cb_bic" className="mono" maxLength={11} value={form.bic} onChange={escribir("bic")} /></Campo>
            <Campo etiqueta="Entidad" id="cb_banco"><input id="cb_banco" maxLength={80} value={form.banco} onChange={escribir("banco")} /></Campo>
          </div>
          <h3 className="seccion-ficha">Contabilidad y saldo inicial</h3>
          <div className="rejilla">
            <Campo etiqueta="Cuenta contable" id="cb_subcuenta"><input id="cb_subcuenta" className="mono" maxLength={12} placeholder="Automático" value={form.subcuenta} onChange={escribir("subcuenta")} /></Campo>
            <Campo etiqueta="Saldo inicial (€)" id="cb_inicial"><input id="cb_inicial" type="number" step="0.01" value={form.saldoInicial} onChange={escribir("saldoInicial")} /></Campo>
            <Campo etiqueta="Fecha del saldo inicial" id="cb_fecha"><input id="cb_fecha" type="date" value={form.fechaSaldoInicial} onChange={escribir("fechaSaldoInicial")} /></Campo>
          </div>
          <h3 className="seccion-ficha">Adeudos y transferencias SEPA</h3>
          <div className="rejilla">
            <Campo etiqueta="Identificador de acreedor" id="cb_ident" ancho={3}><input id="cb_ident" className="mono" maxLength={35} placeholder="Según ficha" value={form.identificadorAcreedor} onChange={escribir("identificadorAcreedor")} /></Campo>
            <Campo etiqueta="Sufijo del ordenante" id="cb_sufijo"><input id="cb_sufijo" className="mono" maxLength={3} value={form.sufijoOrdenante} onChange={escribir("sufijoOrdenante")} /></Campo>
            <Campo etiqueta="Formato de las transferencias" id="cb_version" ancho={3}>
              <select id="cb_version" value={form.versionSepa} onChange={(e) => poner("versionSepa", e.target.value as VersionSepa)}><option value="V2009">SEPA 2009 (pain.001.001.03)</option><option value="V2019">SEPA 2019 (pain.001.001.09)</option></select>
            </Campo>
          </div>
          <h3 className="seccion-ficha">Confirming</h3>
          <div className="rejilla">
            <Campo etiqueta="Formato del fichero" id="cb_confirming" ancho={3}>
              <select id="cb_confirming" value={form.formatoConfirming} onChange={(e) => poner("formatoConfirming", e.target.value as FormatoConfirming)}><option value="Aef">Estándar de la Asociación Española de Factoring</option><option value="Cuaderno68">Cuaderno 68</option></select>
            </Campo>
            <Campo etiqueta="Número de contrato" id="cb_contrato"><input id="cb_contrato" className="mono" maxLength={20} value={form.contratoConfirming} onChange={escribir("contratoConfirming")} /></Campo>
            <Campo etiqueta="Observaciones" id="cb_obs" ancho={6}><textarea id="cb_obs" rows={3} maxLength={1000} value={form.observaciones} onChange={escribir("observaciones")} /></Campo>
          </div>
        </>
      ),
    },
    {
      id: "condiciones", titulo: "Condiciones",
      contenido: CONDICIONES.filter((g) => !g.solo || g.solo === form.tipo).map((g) => (
        <section key={g.titulo}>
          <h3 className="seccion-ficha">{g.titulo}</h3>
          <div className="rejilla">
            {g.campos.map(({ campo, etiqueta, id, tipo }) => (
              <Campo key={campo} etiqueta={etiqueta} id={id}>
                <input id={id} {...(tipo === "fecha" ? { type: "date" } : { type: "number", min: 0, step: tipo === "dias" ? 1 : "any" })} value={form.condiciones[campo]} onChange={(e) => condicion(campo, e.target.value)} />
              </Campo>
            ))}
          </div>
        </section>
      )),
    },
    {
      id: "contacto", titulo: "Contacto",
      contenido: (
        <div className="rejilla">
          {form.acreedorId ? (
            <p className="elegido-documento campo ancho-6">
              <span>Entidad como acreedor</span> <strong><Enlace a={`/proveedores/${form.acreedorId}`}>{form.acreedor || "Ver ficha"}</Enlace></strong>
              <button type="button" className="btn small ghost" onClick={() => setForm((f) => ({ ...f, acreedorId: "", acreedor: "" }))}>Cambiar</button>
            </p>
          ) : <Campo etiqueta="Entidad como acreedor" id="cb_acreedor" ancho={6}><BuscadorProveedor id="cb_acreedor" onElegir={(p) => setForm((f) => ({ ...f, acreedorId: p.id, acreedor: p.nombre }))} /></Campo>}
          <Campo etiqueta="Oficina" id="cb_oficina" ancho={3}><input id="cb_oficina" maxLength={200} value={form.oficina} onChange={escribir("oficina")} /></Campo>
          <Campo etiqueta="Gestor" id="cb_gestor" ancho={3}><input id="cb_gestor" maxLength={200} value={form.gestor} onChange={escribir("gestor")} /></Campo>
          <Campo etiqueta="Teléfono" id="cb_telefono" ancho={3}><input id="cb_telefono" type="tel" maxLength={30} value={form.telefono} onChange={escribir("telefono")} /></Campo>
          <Campo etiqueta="Email" id="cb_email" ancho={3}><input id="cb_email" type="email" maxLength={254} value={form.email} onChange={escribir("email")} /></Campo>
        </div>
      ),
    },
  ];

  if (actual) pestanas.splice(1, 0, { id: "movimientos", titulo: "Movimientos", contenido: <ExtractoDeCuenta cuentaId={actual.id} activa={actual.activa} onCambio={() => { void api.get<CuentaBancaria>(`${RUTA_CUENTAS}/${actual.id}`).then(setActual).catch(() => undefined); onCambio(); }} /> });

  return (
    <>
      <Ficha titulo={actual ? actual.alias : "Nueva cuenta bancaria"} pestanas={pestanas} inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} onGuardar={guardar} onCerrar={onCerrar}
        subtitulo={actual ? (
          <>
            <span className="mono">{actual.codigo}</span>
            <span>· {nombreTipoCuenta(actual.tipo)}</span>
            {actual.saldoCalculado !== undefined && <span>· Saldo <strong>{eur(actual.saldoCalculado)}</strong></span>}
            {!!actual.riesgoDescuento && <span>· Descontado <strong>{eur(actual.riesgoDescuento)}</strong>{actual.condiciones.descuentoLimite ? ` de ${eur(actual.condiciones.descuentoLimite)}` : ""}</span>}
            <span>· Saldo del banco <strong>{eur(actual.saldoActual)}</strong>{actual.saldoActualizadoEn && ` a ${fechaHora(actual.saldoActualizadoEn)}`}</span>
            {actual.saldoContable !== null && actual.saldoContable !== undefined && <span>· Saldo contable <strong>{eur(actual.saldoContable)}</strong></span>}
            {actual.predeterminada && <span className="pill ok">Predeterminada</span>}
            {!actual.activa && <span className="pill">De baja</span>}
          </>
        ) : undefined}
        acciones={actual ? (
          <>
            {actual.activa && !actual.predeterminada && <button type="button" className="btn small terciario" onClick={() => void ya(() => api.post(`${RUTA_CUENTAS}/${actual.id}/predeterminada`), "Cuenta predeterminada.")}>Marcar como predeterminada</button>}
            {actual.activa
              ? <button type="button" className="btn small terciario" onClick={() => setDialogo("baja")}>Dar de baja</button>
              : <button type="button" className="btn small terciario" onClick={() => void ya(() => api.post(`${RUTA_CUENTAS}/${actual.id}/reactivar`), "Cuenta reactivada.")}>Reactivar</button>}
            <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("eliminar")}>Eliminar</button>
            <button type="button" className="btn small secondary" onClick={() => { setSaldo(String(actual.saldoActual)); setDialogo("saldo"); }}>Actualizar saldo</button>
          </>
        ) : undefined} />
      {dialogo === "saldo" && actual && (
        <Modal titulo="Saldo del banco" ancho={380} textoGuardar="Actualizar" conEscape onCerrar={() => setDialogo(null)} onGuardar={() => ya(() => api.put(`${RUTA_CUENTAS}/${actual.id}/saldo`, { saldo: Number(saldo) || 0 }), "Saldo actualizado.")}>
          <Campo etiqueta="Saldo (€)" id="cb_saldo"><input id="cb_saldo" type="number" step="0.01" autoFocus value={saldo} onChange={(e) => setSaldo(e.target.value)} /></Campo>
        </Modal>
      )}
      {(dialogo === "baja" || dialogo === "en-uso") && actual && (
        <Confirmacion titulo={dialogo === "baja" ? `Dar de baja «${actual.alias}»` : `No se puede eliminar «${actual.alias}»`} textoAceptar={actual.activa ? "Dar de baja" : undefined}
          onAceptar={() => ya(() => api.post(`${RUTA_CUENTAS}/${actual.id}/baja`), "Cuenta de baja.")} onCancelar={() => setDialogo(null)}>
          {dialogo === "baja" ? "No se ofrecerá en documentos ni remesas nuevas. El histórico se conserva y se puede reactivar." : uso}
        </Confirmacion>
      )}
      {dialogo === "eliminar" && actual && (
        <Confirmacion titulo={`Eliminar «${actual.alias}»`} textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setDialogo(null)}>Solo es posible si la cuenta no se ha usado.</Confirmacion>
      )}
    </>
  );
}
