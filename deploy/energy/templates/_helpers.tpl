{{- define "energy.podSecurity" -}}
automountServiceAccountToken: false
enableServiceLinks: false
securityContext:
  runAsNonRoot: true
  seccompProfile: { type: RuntimeDefault }
{{- end }}

{{- define "energy.containerSecurity" -}}
securityContext:
  allowPrivilegeEscalation: false
  readOnlyRootFilesystem: true
  capabilities: { drop: [ALL] }
{{- end }}

{{/*
One instance on each machine before there are two on any, and in each zone if there are zones. The arguments are the app,
and what to do when there are not enough machines. One that is gone for half a minute does not come back soon, and by
default Kubernetes would wait for it for five.
*/}}
{{- define "energy.onAppsPool" -}}
nodeSelector: { pool: apps }
tolerations:
  - { key: node.kubernetes.io/unreachable, operator: Exists, effect: NoExecute, tolerationSeconds: 30 }
  - { key: node.kubernetes.io/not-ready, operator: Exists, effect: NoExecute, tolerationSeconds: 30 }
topologySpreadConstraints:
  - maxSkew: 1
    topologyKey: kubernetes.io/hostname
    whenUnsatisfiable: {{ .otherwise }}
    {{- if eq .otherwise "DoNotSchedule" }}
    minDomains: 2
    {{- end }}
    labelSelector: { matchLabels: { app: {{ .app }} } }
    # Without this the instances that an update is about to remove would count too.
    matchLabelKeys: [pod-template-hash]
  - maxSkew: 1
    topologyKey: topology.kubernetes.io/zone
    whenUnsatisfiable: ScheduleAnyway
    labelSelector: { matchLabels: { app: {{ .app }} } }
    matchLabelKeys: [pod-template-hash]
{{- end }}

{{/* The argument is the role: api, notifier or owner. Each has a secret with its name and its password. */}}
{{- define "energy.databaseEnv" -}}
- { name: Database__Host, value: energy-db-rw }
- { name: Database__Name, value: energy }
- { name: Database__RootCertificate, value: /etc/database/ca.crt }
- { name: Database__User, valueFrom: { secretKeyRef: { name: db-{{ . }}, key: username } } }
- { name: Database__Password, valueFrom: { secretKeyRef: { name: db-{{ . }}, key: password } } }
{{- end }}

{{- define "energy.databaseCertificateMount" -}}
- { name: database-certificate, mountPath: /etc/database, readOnly: true }
{{- end }}

{{/* Only the certificate. The key that signs new ones is in the same secret and stays there. */}}
{{- define "energy.databaseCertificateVolume" -}}
- name: database-certificate
  secret: { secretName: energy-db-ca, items: [{ key: ca.crt, path: ca.crt }] }
{{- end }}

{{- define "energy.image" -}}
{{ required (printf "images.%s comes with each deployment" .name) (get .images .name) }}
{{- end }}
