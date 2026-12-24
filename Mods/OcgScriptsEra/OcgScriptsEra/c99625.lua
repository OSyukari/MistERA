-- Succubus of Black Pheromone (99625)
local s,id=GetID()
local SET_SUCCUBUS_GIRL=SET_SUCCUBUS_GIRL or 0xe77
local NECTAR_ID=159850

function s.initial_effect(c)
	-- Can activate from hand if you control no monsters
	local eh=Effect.CreateEffect(c)
	eh:SetType(EFFECT_TYPE_SINGLE)
	eh:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	eh:SetCondition(s.handcon)
	c:RegisterEffect(eh)
	-- ①a Activate: Special Summon as Effect Monster (Spellcaster/Fiend/DARK/Lv6/1700/2000/Female)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	-- ①b Activate in Chain to opponent's gendered monster effect: SS self, optionally pay 500 LP to negate
	local e1b=Effect.CreateEffect(c)
	e1b:SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_NEGATE)
	e1b:SetType(EFFECT_TYPE_ACTIVATE)
	e1b:SetCode(EVENT_CHAINING)
	e1b:SetCountLimit(1,id)
	e1b:SetCondition(s.negcon)
	e1b:SetTarget(s.negtg)
	e1b:SetOperation(s.negop)
	c:RegisterEffect(e1b)
	-- ② While in MZone: other face-up Succubus Girl cards cannot be targeted by opponent's effects
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e2:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetTargetRange(LOCATION_ONFIELD,0)
	e2:SetTarget(s.tgtg)
	e2:SetValue(aux.tgoval)
	c:RegisterEffect(e2)
	-- ③ Either End Phase mandatory (in MZone): lose 500 LP, generate Sage's Nectar, send self to GY
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_TOGRAVE)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1)
	e3:SetOperation(s.epop)
	c:RegisterEffect(e3)
end

function s.handcon(e)
	return Duel.GetFieldGroupCount(e:GetHandlerPlayer(),LOCATION_MZONE,0)==0
end
function s.cansummon(tp)
	return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsPlayerCanSpecialSummonMonster(tp,id,SET_SUCCUBUS_GIRL,TYPES_EFFECT_TRAP_MONSTER,1700,2000,6,RACE_SPELLCASTER,ATTRIBUTE_DARK)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return s.cansummon(tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,e:GetHandler(),1,0,0)
end
function s.summon_self(c,tp)
	c:AddMonsterAttribute(TYPE_EFFECT+TYPE_TRAP,ATTRIBUTE_DARK,RACE_SPELLCASTER,6,1700,2000)
	if Duel.SpecialSummonStep(c,SUMMON_VALUE_SELF,tp,tp,true,false,POS_FACEUP) then
		local er=Effect.CreateEffect(c)
		er:SetType(EFFECT_TYPE_SINGLE)
		er:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		er:SetCode(EFFECT_ADD_RACE)
		er:SetValue(RACE_FIEND)
		er:SetReset(RESET_EVENT+RESETS_STANDARD)
		c:RegisterEffect(er)
		Era.SetGender(c,c,ERA_GENDER_FEMALE)
		Duel.SpecialSummonComplete()
		return true
	end
	return false
end
function s.apply_ex_lock(c,tp)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e1:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e1:SetTargetRange(1,0)
	e1:SetTarget(s.splimit)
	e1:SetReset(RESET_PHASE+PHASE_END,2)
	Duel.RegisterEffect(e1,tp)
end
function s.splimit(e,c)
	return c:IsLocation(LOCATION_EXTRA) and not c:IsSetCard(SET_SUCCUBUS_GIRL)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and s.cansummon(tp) then
		s.summon_self(c,tp)
	end
	s.apply_ex_lock(c,tp)
end

function s.negcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==1-tp and re:IsActiveType(TYPE_MONSTER) and Era.IsGendered(re:GetHandler()) and Duel.IsChainNegatable(ev)
end
function s.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return s.cansummon(tp) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,e:GetHandler(),1,0,0)
end
function s.negop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and s.cansummon(tp) and s.summon_self(c,tp) then
		if Duel.CheckLPCost(tp,500) and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
			Duel.PayLPCost(tp,500)
			Duel.NegateActivation(ev)
		end
	end
	s.apply_ex_lock(c,tp)
end

function s.tgtg(e,c)
	return c~=e:GetHandler() and c:IsFaceup() and c:IsSetCard(SET_SUCCUBUS_GIRL)
end

function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"pheromone",c,0,c,tp)
	if Duel.GetFlagEffect(tp,79905)==0 then
		Duel.SetLP(tp,math.max(0,Duel.GetLP(tp)-500))
	end
	local tok=Duel.CreateToken(tp,NECTAR_ID)
	Duel.SendtoGrave(tok,REASON_EFFECT)
	if c:IsRelateToEffect(e) and c:IsLocation(LOCATION_MZONE) then
		Duel.SendtoGrave(c,REASON_EFFECT)
	end
end
