-- Succubus Magic Expand (79905)
local s,id=GetID()
local SET_SUCCUBUS_GIRL=SET_SUCCUBUS_GIRL or 0xe77

function s.initial_effect(c)
	-- ① Apply effects based on Succubus Girl monster count (1+: heal 100 per GY SG Spell; 2+: heal 300 per SG monster; 3+: no LP loss/cost this turn)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_RECOVER)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② GY trigger: when your Succubus Girl monster activates its effect, Set this card (banish when it leaves field)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_CHAIN_SOLVED)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id)
	e2:SetCondition(s.setcon)
	e2:SetTarget(s.settg)
	e2:SetOperation(s.setop)
	c:RegisterEffect(e2)
end

function s.sgmon(c)
	return c:IsFaceup() and c:IsSetCard(SET_SUCCUBUS_GIRL)
end
function s.sgspell(c)
	return c:IsSetCard(SET_SUCCUBUS_GIRL) and c:IsType(TYPE_SPELL)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.IsExistingMatchingCard(s.sgmon,tp,LOCATION_MZONE,0,1,nil)
			and Duel.IsExistingMatchingCard(s.sgspell,tp,LOCATION_GRAVE,0,1,nil)
	end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local sg=Duel.GetMatchingGroup(s.sgmon,tp,LOCATION_MZONE,0,nil)
	local ct=#sg
	if ct==0 then return end
	Era.Trigger(c,"expand",sg,ct,sg:GetFirst(),tp)
	local gct=Duel.GetMatchingGroupCount(s.sgspell,tp,LOCATION_GRAVE,0,nil)
	if gct>0 then
		Duel.Recover(tp,gct*100,REASON_EFFECT)
	end
	if ct>=2 then
		Duel.Recover(tp,ct*300,REASON_EFFECT)
	end
	if ct>=3 then
		Duel.RegisterFlagEffect(tp,79905,RESET_PHASE+PHASE_END,0,1)
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_FIELD)
		e1:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
		e1:SetCode(EFFECT_LPCOST_CHANGE)
		e1:SetTargetRange(1,0)
		e1:SetValue(0)
		e1:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(e1,tp)
	end
end

function s.setcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==tp and re:IsActiveType(TYPE_MONSTER) and re:GetHandler():IsSetCard(SET_SUCCUBUS_GIRL)
end
function s.settg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():IsSSetable() end
	Duel.SetOperationInfo(0,CATEGORY_LEAVE_GRAVE,e:GetHandler(),1,0,0)
end
function s.setop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and c:IsSSetable() and Duel.SSet(tp,c)>0 then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_LEAVE_FIELD_REDIRECT)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_REDIRECT)
		e1:SetValue(LOCATION_REMOVED)
		c:RegisterEffect(e1)
	end
end
