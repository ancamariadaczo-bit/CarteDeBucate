import {
    recipeExistsBySourceUrl,
    saveRecipeToApi
} from "./api/recipeApiClient.js";
import { getCurrentUser } from "./api/authenticationApiClient.js";
import {
    getAccessToken,
    getAuthenticationStateFromStorageChange,
    removeAccessToken
} from "./auth/authStorage.js";
import { resolveAuthenticationState } from "./auth/authenticationState.js";
import { initializeEditController } from "./controllers/editController.js";

let recipePayload = null;
let payloadReadError = null;

const reportError = error => {
    console.error(error);
};

try {
    recipePayload = localStorage.getItem("recipeToPrint");
} catch (error) {
    console.error(error);
    payloadReadError = error;
}

async function login() {
    const response = await chrome.runtime.sendMessage({
        type: "LOGIN"
    });

    if (!response?.success) {
        throw new Error(
            response?.error ?? "Login failed."
        );
    }
}

const editorController = initializeEditController({
    document,
    recipePayload,
    payloadReadError,
    saveRecipe: recipe => {
        localStorage.setItem("recipeToPrint", JSON.stringify(recipe));
    },
    navigateToPrint: () => {
        window.location.href = chrome.runtime.getURL("print.html");
    },
    saveRecipeToApi: async recipe => {
        const accessToken = await getAccessToken();

        return saveRecipeToApi(
            recipe,
            accessToken
        );
    },
    recipeExistsBySourceUrl: async sourceUrl => {
        const accessToken = await getAccessToken();

        return recipeExistsBySourceUrl(
            sourceUrl,
            accessToken
        );
    },
    removeAccessToken,
    login,
    initialIsAuthenticationResolved: false,
    closeWindow: () => {
        window.close();
    },
    reportError
});

let authenticationStateRevision = 0;

function handleStorageChange(changes, areaName) {
    const isAuthenticated = getAuthenticationStateFromStorageChange(
        changes,
        areaName
    );

    if (isAuthenticated === null) {
        return;
    }

    authenticationStateRevision += 1;
    editorController.setAuthenticationState(isAuthenticated);
}

chrome.storage.onChanged.addListener(handleStorageChange);

window.addEventListener("unload", () => {
    chrome.storage.onChanged.removeListener(handleStorageChange);
}, { once: true });

const initialAuthenticationRevision = authenticationStateRevision;

void resolveAuthenticationState({
    getAccessToken,
    getCurrentUser,
    removeAccessToken,
    reportError
}).then(isAuthenticated => {
    if (authenticationStateRevision === initialAuthenticationRevision) {
        editorController.setAuthenticationState(isAuthenticated);
    }
}).catch(reportError);
