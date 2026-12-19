--E.R.A.ShadDOLL.Construct
function c59532.initial_effect(c)
	--fusion material: El Shaddoll Construct (20366274) + Ritual/Fusion/Synchro/Xyz/Link or 179530
	c:EnableReviveLimit()
	aux.AddFusionProcFun2(c,aux.FilterBoolFunction(Card.IsFusionCode,20366274),c59532.matfilter2,true)
	--① Battle Phase: opponent cannot target your "Shaddoll" cards
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e1:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetTargetRange(LOCATION_ONFIELD,0)
	e1:SetCondition(c59532.bpcon)
	e1:SetTarget(aux.TargetBoolFunction(Card.IsSetCard,SET_SHADDOLL))
	e1:SetValue(aux.tgoval)
	c:RegisterEffect(e1)
	--②a piercing battle damage
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetCode(EFFECT_PIERCE)
	c:RegisterEffect(e2)
	--②b Battle Phase: +500 ATK per "Shaddoll" monster in your GY/banishment
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetCode(EFFECT_UPDATE_ATTACK)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCondition(c59532.bpcon)
	e3:SetValue(c59532.atkval)
	c:RegisterEffect(e3)
	--③ on Fusion Summon: extra attacks this turn up to distinct "Shaddoll" S/Ts in GY/banishment
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e4:SetCode(EVENT_SPSUMMON_SUCCESS)
	e4:SetCondition(c59532.excon)
	e4:SetOperation(c59532.exop)
	c:RegisterEffect(e4)
	--④ battle damage to valid opponent duelist: torment event
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e5:SetCode(EVENT_BATTLE_DAMAGE)
	e5:SetCondition(c59532.dmgcon)
	e5:SetOperation(c59532.dmgop)
	c:RegisterEffect(e5)
end
function c59532.matfilter2(c)
	return c:IsFusionType(TYPE_RITUAL+TYPE_FUSION+TYPE_SYNCHRO+TYPE_XYZ+TYPE_LINK) or c:IsFusionCode(179530)
end
function c59532.bpcon(e)
	local ph=Duel.GetCurrentPhase()
	return ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE
end
function c59532.atkfilter(c)
	return (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:IsSetCard(SET_SHADDOLL) and c:IsType(TYPE_MONSTER)
end
function c59532.atkval(e,c)
	return Duel.GetMatchingGroupCount(c59532.atkfilter,c:GetControler(),LOCATION_GRAVE+LOCATION_REMOVED,0,nil)*500
end
function c59532.excon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetHandler():IsSummonType(SUMMON_TYPE_FUSION)
end
function c59532.stfilter(c)
	return (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:IsSetCard(SET_SHADDOLL) and c:IsType(TYPE_SPELL+TYPE_TRAP)
end
function c59532.exop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	local g=Duel.GetMatchingGroup(c59532.stfilter,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,nil)
	local ct=g:GetClassCount(Card.GetCode)
	if ct>0 then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_EXTRA_ATTACK)
		e1:SetValue(ct)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		c:RegisterEffect(e1)
	end
end
function c59532.dmgcon(e,tp,eg,ep,ev,re,r,rp)
	return ep~=tp and ev>0 and Era.DuelistCode(1-tp)>0
end
function c59532.dmgop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"torment",nil,ev,c)
end
