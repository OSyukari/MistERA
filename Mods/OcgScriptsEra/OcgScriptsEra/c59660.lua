--59660 スタチューチュー・ウィッチ (Sucking Statue Witch)
local s,id=GetID()
local SET_SUCKING_STATUE=SET_SUCKING_STATUE or 0xe79
local COUNTER_MALIGNANT=COUNTER_MALIGNANT or 0x1e0b

function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcFun2(c,s.mat1,s.mat2,true)
	--① On Fusion Summon (HOPT): Set 1 Sucking Statue Spell/Trap from Deck
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetCondition(function(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_FUSION) end)
	e1:SetTarget(s.settg)
	e1:SetOperation(s.setop)
	c:RegisterEffect(e1)
	--Silent watcher: record if battle opponent had Malignant Counter before damage calc
	local ew=Effect.CreateEffect(c)
	ew:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	ew:SetCode(EVENT_BATTLE_CONFIRM)
	ew:SetOperation(s.watchop)
	c:RegisterEffect(ew)
	--② End of Damage Step: if this card battled a monster with Malignant Counter, recover LP (half orig ATK, or full if orig Female) + sex event
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_RECOVER)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetCode(EVENT_DAMAGE_STEP_END)
	e2:SetCondition(s.reccon)
	e2:SetTarget(s.rectg)
	e2:SetOperation(s.recop)
	c:RegisterEffect(e2)
	--③ Before damage calc: when your orig EARTH/Elemental/Female Fusion battles opp monster, grant piercing + both battle indestructible until end of BP
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e3:SetCode(EVENT_PRE_DAMAGE_CALCULATE)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,0,EFFECT_COUNT_CODE_CHAIN)
	e3:SetCondition(s.btcon)
	e3:SetOperation(s.btop)
	c:RegisterEffect(e3)
end

function s.mat1(c)
	return c:IsFusionAttribute(ATTRIBUTE_EARTH) and c:IsRace(RACE_ELEMENTAL)
end
function s.mat2(c)
	return Era.IsFemale(c)
end

function s.setfilter(c)
	return c:IsSetCard(SET_SUCKING_STATUE) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsSSetable()
end
function s.settg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.setfilter,tp,LOCATION_DECK,0,1,nil) end
end
function s.setop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SET)
	local g=Duel.SelectMatchingCard(tp,s.setfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then
		Duel.SSet(tp,g)
	end
end

function s.watchop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=c:GetBattleTarget()
	if bc and bc:IsControler(1-tp) and bc:GetCounter(COUNTER_MALIGNANT)>0 then
		c:RegisterFlagEffect(id,RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_DAMAGE,0,1)
	end
end

function s.reccon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=c:GetBattleTarget()
	return bc and bc:IsControler(1-tp) and (c:GetFlagEffect(id)>0 or (bc:IsOnField() and bc:GetCounter(COUNTER_MALIGNANT)>0))
end
function s.rectg(e,tp,eg,ep,ev,re,r,rp,chk)
	local bc=e:GetHandler():GetBattleTarget()
	if chk==0 then return bc~=nil end
	local baseAtk=math.max(0,bc:GetBaseAttack())
	local female=(Era.BaseGender(bc)==ERA_GENDER_FEMALE or Era.BaseGender(bc)==ERA_GENDER_FUTANARI)
	local val=female and baseAtk or math.floor(baseAtk/2)
	Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,val)
end
function s.recop(e,tp,eg,ep,ev,re,r,rp)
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
	if val>0 then
		Duel.Recover(tp,val,REASON_EFFECT)
	end
end

function s.isOrigEarthElemFemaleFusion(c)
	if not c or not c:IsFaceup() then return false end
	local bg=Era.BaseGender(c)
	return c:IsOriginalType(TYPE_FUSION) and c:GetOriginalAttribute()==ATTRIBUTE_EARTH
		and c:IsOriginalRace(RACE_ELEMENTAL) and (bg==ERA_GENDER_FEMALE or bg==ERA_GENDER_FUTANARI)
end
function s.btcon(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	local d=Duel.GetAttackTarget()
	if not a or not d then return false end
	local my,opp
	if a:IsControler(tp) then my,opp=a,d else my,opp=d,a end
	return opp:IsControler(1-tp) and s.isOrigEarthElemFemaleFusion(my)
end
function s.btop(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	local d=Duel.GetAttackTarget()
	if not a or not d then return end
	local my,opp
	if a:IsControler(tp) then my,opp=a,d else my,opp=d,a end
	local c=e:GetHandler()
	if my:IsRelateToBattle() then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_PIERCE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_BATTLE)
		my:RegisterEffect(e1)
		local e2=Effect.CreateEffect(c)
		e2:SetType(EFFECT_TYPE_SINGLE)
		e2:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
		e2:SetValue(1)
		e2:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_BATTLE)
		my:RegisterEffect(e2)
	end
	if opp:IsRelateToBattle() then
		local e3=Effect.CreateEffect(c)
		e3:SetType(EFFECT_TYPE_SINGLE)
		e3:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
		e3:SetValue(1)
		e3:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_BATTLE)
		opp:RegisterEffect(e3)
	end
end
