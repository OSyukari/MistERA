--99603 DNA強化改造手術 (DNA Enhancement Surgery)
local s,id=GetID()
local MODES={
	{ATTRIBUTE_LIGHT,RACE_MACHINE},
	{ATTRIBUTE_DARK,RACE_FIEND},
	{ATTRIBUTE_EARTH,RACE_PLANT},
	{ATTRIBUTE_WATER,RACE_AQUA},
	{ATTRIBUTE_FIRE,RACE_DRAGON},
	{ATTRIBUTE_WIND,RACE_BEAST},
}
function s.initial_effect(c)
	c:SetUniqueOnField(1,0,id)
	--Activate: declare 1 of 6 modes
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--Continuous Attribute & Race change for female monsters you control (unaffected by immunity)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
	e2:SetCode(EFFECT_CHANGE_ATTRIBUTE)
	e2:SetRange(LOCATION_SZONE)
	e2:SetTargetRange(LOCATION_MZONE,0)
	e2:SetCondition(s.modecon)
	e2:SetTarget(s.femtg)
	e2:SetValue(s.attrval)
	c:RegisterEffect(e2)
	local e3=e2:Clone()
	e3:SetCode(EFFECT_CHANGE_RACE)
	e3:SetValue(s.raceval)
	c:RegisterEffect(e3)
	--Mode 1: Spell immunity
	local e4=e2:Clone()
	e4:SetCode(EFFECT_IMMUNE_EFFECT)
	e4:SetCondition(function(e) return e:GetHandler():GetFlagEffectLabel(id)==1 end)
	e4:SetValue(function(e,te) return te:IsActiveType(TYPE_SPELL) end)
	c:RegisterEffect(e4)
	--Mode 2: +1000 ATK
	local e5=e2:Clone()
	e5:SetCode(EFFECT_UPDATE_ATTACK)
	e5:SetCondition(function(e) return e:GetHandler():GetFlagEffectLabel(id)==2 end)
	e5:SetValue(1000)
	c:RegisterEffect(e5)
	--Mode 3: Trap immunity
	local e6=e2:Clone()
	e6:SetCode(EFFECT_IMMUNE_EFFECT)
	e6:SetCondition(function(e) return e:GetHandler():GetFlagEffectLabel(id)==3 end)
	e6:SetValue(function(e,te) return te:IsActiveType(TYPE_TRAP) and te:GetOwner()~=e:GetHandler() end)
	c:RegisterEffect(e6)
	--Mode 4: Battle indestructible
	local e7=e2:Clone()
	e7:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
	e7:SetCondition(function(e) return e:GetHandler():GetFlagEffectLabel(id)==4 end)
	e7:SetValue(1)
	c:RegisterEffect(e7)
	--Mode 5: Cannot be targeted by opponent's effects
	local e8=e2:Clone()
	e8:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e8:SetCondition(function(e) return e:GetHandler():GetFlagEffectLabel(id)==5 end)
	e8:SetValue(aux.tgoval)
	c:RegisterEffect(e8)
	--Mode 6: Cannot be destroyed by battle or card effects
	local e9=e2:Clone()
	e9:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e9:SetCondition(function(e) return e:GetHandler():GetFlagEffectLabel(id)==6 end)
	e9:SetValue(1)
	c:RegisterEffect(e9)
	local e9b=e9:Clone()
	e9b:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
	c:RegisterEffect(e9b)
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) then return end
	local sel=Duel.SelectOption(tp,
		aux.Stringid(id,0),aux.Stringid(id,1),aux.Stringid(id,2),
		aux.Stringid(id,3),aux.Stringid(id,4),aux.Stringid(id,5))+1
	c:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD,0,1,sel)
	Era.Trigger(c,"surgery",nil,sel,c)
end

function s.modecon(e)
	return e:GetHandler():GetFlagEffect(id)>0
end
function s.femtg(e,c)
	return c:IsFaceup() and Era.IsFemale(c)
end
function s.attrval(e,c)
	local m=MODES[e:GetHandler():GetFlagEffectLabel(id)]
	return m and m[1] or 0
end
function s.raceval(e,c)
	local m=MODES[e:GetHandler():GetFlagEffectLabel(id)]
	return m and m[2] or 0
end
