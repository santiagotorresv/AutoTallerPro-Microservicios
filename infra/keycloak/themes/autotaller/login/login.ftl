<#-- Adapted from the Keycloak 26.8.2 keycloak.v2 login template under Apache-2.0. -->
<#import "template.ftl" as layout>
<#import "field.ftl" as field>
<#import "buttons.ftl" as buttons>
<#import "social-providers.ftl" as identityProviders>
<#import "passkeys.ftl" as passkeys>

<#assign accountErrors = [
    msg("invalidUserMessage"), msg("invalidUsernameMessage"), msg("invalidUsernameOrEmailMessage"),
    msg("invalidPasswordMessage"), msg("accountDisabledMessage"), msg("accountTemporarilyDisabledMessage"),
    msg("accountPermanentlyDisabledMessage"), msg("emailExistsMessage"), msg("usernameExistsMessage")
]>
<#assign credentialsRejected = messagesPerField.existsError("username", "password")
    || (message?has_content && message.type == "error" && accountErrors?seq_contains(message.summary))>
<#assign enteredUsername = (login.username!'')>
<#if credentialsRejected && !usernameHidden?? && !enteredUsername?has_content>
    <#assign enteredUsername = (auth.attemptedUsername!'')>
</#if>

<@layout.registrationLayout displayMessage=!credentialsRejected displayInfo=realm.password && realm.registrationAllowed && !registrationDisabled??; section>
    <#if section == "header">
        ${msg("loginAccountTitle")}
    <#elseif section == "form">
        <div id="kc-form">
            <div id="kc-form-wrapper">
                <#if realm.password>
                    <#if credentialsRejected>
                        <div id="autotaller-login-rejection" class="${properties.kcAlertClass!} pf-m-danger" role="alert">
                            <div class="${properties.kcAlertIconClass!}" aria-hidden="true">
                                <span class="${properties.kcFeedbackErrorIcon!}"></span>
                            </div>
                            <span class="${properties.kcAlertTitleClass!} kc-feedback-text">${msg("autotallerInvalidCredentials")}</span>
                        </div>
                    </#if>
                    <form id="kc-form-login" class="${properties.kcFormClass!}" action="${url.loginAction}" method="post"
                          onsubmit="login.disabled = true; return true;" novalidate
                          data-username-required="${msg('autotallerUsernameRequired')}"
                          data-username-too-long="${msg('autotallerUsernameTooLong')}"
                          data-password-required="${msg('autotallerPasswordRequired')}">
                        <#if !usernameHidden??>
                            <#assign usernameLabel = msg("username")>
                            <#if realm.loginWithEmailAllowed>
                                <#assign usernameLabel = realm.registrationEmailAsUsername?then(msg("email"), msg("usernameOrEmail"))>
                            </#if>
                            <@field.input name="username" label=usernameLabel value=enteredUsername error="" autofocus=true
                                autocomplete=(enableWebAuthnConditionalUI?has_content)?then("username webauthn", "username") />
                        </#if>
                        <@field.password name="password" label=msg("password") error="" forgotPassword=realm.resetPasswordAllowed
                            autofocus=usernameHidden?? autocomplete="current-password">
                            <#if realm.rememberMe && !usernameHidden??>
                                <@field.checkbox name="rememberMe" label=msg("rememberMe") value=login.rememberMe?? />
                            </#if>
                        </@field.password>
                        <input type="hidden" id="id-hidden-input" name="credentialId" <#if auth.selectedCredential?has_content>value="${auth.selectedCredential}"</#if>/>
                        <@buttons.loginButton />
                    </form>
                    <template id="autotaller-login-field-error">
                        <div class="${properties.kcFormHelperTextClass!}" role="alert">
                            <div class="${properties.kcInputHelperTextClass!}">
                                <div class="${properties.kcInputHelperTextItemClass!} ${properties.kcError!}">
                                    <span class="${properties.kcInputErrorMessageClass!}" data-field-message></span>
                                </div>
                            </div>
                        </div>
                    </template>
                    <script type="module" src="${url.resourcesPath}/js/login-validation.js"></script>
                </#if>
            </div>
        </div>
        <@passkeys.conditionalUIData />
    <#elseif section == "socialProviders">
        <#if realm.password && social?? && social.providers?has_content>
            <@identityProviders.show social=social />
        </#if>
    <#elseif section == "info">
        <#if realm.password && realm.registrationAllowed && !registrationDisabled??>
            <div id="kc-registration-container">
                <div id="kc-registration">
                    <span>${msg("noAccount")} <a href="${url.registrationUrl}">${msg("doRegister")}</a></span>
                </div>
            </div>
        </#if>
    </#if>
</@layout.registrationLayout>
