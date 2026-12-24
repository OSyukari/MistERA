--59661 スタチューチュー・アークウィッチ (Sucking Statue Archwitch)
local s,id=GetID()
local COUNTER_MALIGNANT=COUNTER_MALIGNANT or 0x1e0b
local function getPlayerMalignant(p)
	return Duel.GetFlagEffect(p,COUNTER_MALIGNANT)>0 and Duel.GetFlagEffectLabel(p,COUNTER_MALIGNANT) or 0
end

function s.initial_effect(c)
	c:EnableReviveLimit()
	c:SetUniqueOnField(1,0,id)
	aux.AddFusionProcFun2(c,s.mat1,s.mat2,true)
	--① On Fusion Summon (HOPT, mandatory): place 1 Malignant Counter on all face-up monsters
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_COUNTER)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetCondition(function(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_FUSION) end)
	e1:SetOperation(s.ctop)
	c:RegisterEffect(e1)
	--② Continuous: gain 300 ATK per Malignant Counter on the field
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCode(EFFECT_UPDATE_ATTACK)
	e2:SetValue(function(e) return Duel.GetCounter(e:GetHandlerPlayer(),LOCATION_MZONE,LOCATION_MZONE,COUNTER_MALIGNANT)*300 end)
	c:RegisterEffect(e2)
	--Silent watcher: record if battle opponent had Malignant Counter before damage calc
	local ew=Effect.CreateEffect(c)
	ew:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	ew:SetCode(EVENT_BATTLE_CONFIRM)
	ew:SetOperation(s.watchop)
	c:RegisterEffect(ew)
	--③ End of Damage Step: gain ATK equal to half (or full if orig Female) of opponent's orig ATK + sex event
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_ATKCHANGE)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_DAMAGE_STEP_END)
	e3:SetCondition(s.atkcon)
	e3:SetOperation(s.atkop)
	c:RegisterEffect(e3)
	--④ Continuous: while opp has 5+ player Malignant Counters, opp cannot search & cannot activate GY/Banished effects
	local e4a=Effect.CreateEffect(c)
	e4a:SetType(EFFECT_TYPE_FIELD)
	e4a:SetCode(EFFECT_CANNOT_TO_HAND)
	e4a:SetRange(LOCATION_MZONE)
	e4a:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e4a:SetTargetRange(0,1)
	e4a:SetCondition(s.lockcon)
	e4a:SetTarget(aux.TargetBoolFunction(Card.IsLocation,LOCATION_DECK))
	c:RegisterEffect(e4a)
	local e4b=Effect.CreateEffect(c)
	e4b:SetType(EFFECT_TYPE_FIELD)
	e4b:SetCode(EFFECT_CANNOT_ACTIVATE)
	e4b:SetRange(LOCATION_MZONE)
	e4b:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e4b:SetTargetRange(0,1)
	e4b:SetCondition(s.lockcon)
	e4b:SetValue(function(_,re) return re:GetActivateLocation()&(LOCATION_GRAVE+LOCATION_REMOVED)~=0 end)
	c:RegisterEffect(e4b)
end

function s.mat1(c)
	return c:IsFusionAttribute(ATTRIBUTE_EARTH) and c:IsRace(RACE_ELEMENTAL) and c:IsFusionType(TYPE_FUSION)
end
function s.mat2(c)
	return Era.IsFemale(c)
end

function s.ctop(e,tp,eg,ep,ev,re,r,rp)
	local g=Duel.GetMatchingGroup(Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	for tc in aux.Next(g) do
		tc:EnableCounterPermit(COUNTER_MALIGNANT,LOCATION_ONFIELD)
		tc:AddCounter(COUNTER_MALIGNANT,1)
	end
end

function s.watchop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=c:GetBattleTarget()
	if bc and bc:IsControler(1-tp) and bc:GetCounter(COUNTER_MALIGNANT)>0 then
		c:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_DAMAGE,0,1)
	end
end

function s.atkcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=c:GetBattleTarget()
	return bc and bc:IsControler(1-tp) and (c:GetFlagEffect(id)>0 or (bc:IsOnField() and bc:GetCounter(COUNTER_MALIGNANT)>0))
end
function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=c:GetBattleTarget()
	if not bc then return end
	local baseAtk=math.max(0,bc:GetBaseAttack())
	local female=(Era.BaseGender(bc)==ERA_GENDER_FEMALE or Era.BaseGender(bc)==ERA_GENDER_FUTANARI)
	local val=female and baseAtk or math.floor(baseAtk/2)
	if female then
		if bc:IsOnField() and not bc:IsStatus(STATUS_BATTLE_DESTROYED) then
			Era.Trigger(c,"battle_female",bc,1,c,tp)
		else
			Era.Trigger(c,"battle_female_destroyed",nil,1,c,tp)
		end
	else
		Era.Trigger(c,"battle_other",nil,1,c,tp)
	end
	if val>0 and c:IsFaceup() and c:IsRelateToEffect(e) then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_UPDATE_ATTACK)
		e1:SetValue(val)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_DISABLE)
		c:RegisterEffect(e1)
	end
end

function s.lockcon(e)
	return getPlayerMalignant(1-e:GetHandlerPlayer())>=5
end
