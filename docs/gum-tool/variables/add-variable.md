# Add Variable

### Introduction

The Add Variable button can be clicked to add new variables to a selected screen, component, or behavior. Variables added to screens and components are referred to as _custom variables._ Custom variables differ from variables which come from standard elements in the following ways:

* Custom variables are defined at the screen or component level and cannot be added to standard elements
* Custom variables can be renamed
* Custom variables can be deleted
* Custom variables do not have automatic built-in functionality, although they can be used in [Variable References](../gum-elements/general-properties/variable-references.md)

### Adding Variables

To add a variable, select a screen or component and click the Add Variables button.

<figure><img src="../../.gitbook/assets/AddVariableButton.png" alt=""><figcaption><p>Add Variable button in the Variables tab</p></figcaption></figure>

Select the variable type and enter the variable's name in the popup window.

<figure><img src="../../.gitbook/assets/AddVariableWindow.png" alt=""><figcaption><p>Add Variable popup window</p></figcaption></figure>

Newly added variables appear in the Variables tab.

<figure><img src="../../.gitbook/assets/NewVariable.png" alt=""><figcaption><p>New variable in the Variables tab</p></figcaption></figure>

Custom variables can be edited just like any other variable but they do not have any built-in behavior such as modifying the appearance of objects in the Editor tab.

### Removing Custom Variables

Custom variables can be removed by right-clicking on the variable and selecting the Delete Variable item.

<figure><img src="../../.gitbook/assets/RightClick1.png" alt=""><figcaption><p>Delete Variable right-click item</p></figcaption></figure>

### Editing Variables

Existing custom variables can be edited by right-clicking on the variable and selecting the Edit Variable item.

<figure><img src="../../.gitbook/assets/RightClick1.png" alt=""><figcaption><p>Edit Variable right-click item</p></figcaption></figure>

Custom variable names and types can be changed. Changing the type converts every value set for the variable, including on instances. A value the new type cannot hold, such as 1.5 as an int, is cleared.

{% hint style="info" %}
Converting the values is available in January 2027, or now if building Gum from source. Earlier versions clear them.
{% endhint %}

<figure><img src="../../.gitbook/assets/06_21 06 19.png" alt=""><figcaption><p>Custom variables can be edited</p></figcaption></figure>
