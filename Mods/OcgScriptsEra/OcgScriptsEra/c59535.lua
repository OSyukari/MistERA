--E.R.A.ShadDOLL.Vestarna
function c59535.initial_effect(c)
	--fusion material: 1 "Shaddoll" monster + 1 DARK Spellcaster monster or 179530
	c:EnableReviveLimit()
	aux.AddFusionProcFun2(c,aux.FilterBoolFunction(Card.IsFusionSetCard,SET_SHADDOLL),c59535.matfilter2,true)
	--①a +200 ATK per distinct "Shaddoll" card on your field/GY
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetRange(LOCATION_MZONE)
	e1:SetValue(c59535.atkval)
	c:RegisterEffect(e1)
	--①b Battle Phase: female opponent duelist cannot activate monster effects
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e2:SetCode(EFFECT_CANNOT_ACTIVATE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetTargetRange(0,1)
	e2:SetCondition(c59535.actcon)
	e2:SetValue(c59535.actlimit)
	c:RegisterEffect(e2)
	--②a attack all opponent monsters + piercing
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetCode(EFFECT_ATTACK_ALL)
	e3:SetValue(1)
	c:RegisterEffect(e3)
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_SINGLE)
	e4:SetCode(EFFECT_PIERCE)
	c:RegisterEffect(e4)
	--②b battle damage to female opponent duelist: evil-flame torment event
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e5:SetCode(EVENT_BATTLE_DAMAGE)
	e5:SetCondition(c59535.dmgcon)
	e5:SetOperation(c59535.dmgop)
	c:RegisterEffect(e5)
	--③ your Main/Battle Phase (HOPT): banish from field or GY; full Stamina/Energy recovery event
	local e6=Effect.CreateEffect(c)
	e6:SetDescription(aux.Stringid(59535,0))
	e6:SetType(EFFECT_TYPE_QUICK_O)
	e6:SetCode(EVENT_FREE_CHAIN)
	e6:SetRange(LOCATION_MZONE+LOCATION_GRAVE)
	e6:SetCountLimit(1,59535)
	e6:SetHintTiming(0,TIMING_MAIN_END+TIMING_BATTLE_START+TIMING_BATTLE_END)
	e6:SetCondition(c59535.healcon)
	e6:SetCost(aux.bfgcost)
	e6:SetOperation(c59535.healop)
	c:RegisterEffect(e6)
end
function c59535.matfilter2(c)
	return (c:IsRace(RACE_SPELLCASTER) and c:IsFusionAttribute(ATTRIBUTE_DARK)) or c:IsFusionCode(179530)
end
function c59535.atkfilter(c)
	return (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup()) and c:IsSetCard(SET_SHADDOLL)
end
function c59535.atkval(e,c)
	local g=Duel.GetMatchingGroup(c59535.atkfilter,c:GetControler(),LOCATION_ONFIELD+LOCATION_GRAVE,0,nil)
	return g:GetClassCount(Card.GetCode)*200
end
function c59535.actcon(e)
	local ph=Duel.GetCurrentPhase()
	return ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE and Era.IsFemaleOpponentDuelist(e:GetHandlerPlayer())
end
function c59535.actlimit(e,re,tp)
	return re:IsActiveType(TYPE_MONSTER)
end
function c59535.dmgcon(e,tp,eg,ep,ev,re,r,rp)
	return ep~=tp and ev>0 and Era.IsFemaleOpponentDuelist(tp)
end
function c59535.dmgop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"flame",nil,ev,c)
end
function c59535.healcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return Duel.GetCurrentChain()==0 and Duel.GetTurnPlayer()==tp
		and (ph==PHASE_MAIN1 or ph==PHASE_MAIN2 or (ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE))
		and Era.IsFemaleOpponentDuelist(tp)
end
function c59535.healop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"heal",nil,0,c)
end
