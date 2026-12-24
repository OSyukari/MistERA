-- 59870 Lacrima.alc (ラクリモーサ.alc)
local s,id=GetID()
local SET_DOT_ALC=SET_DOT_ALC or 0xe3b
local LINK_ONCE_FLAG=id+300000
local function isEra(c) return Era.IsEraCard(c) or c:IsSetCard(SET_DOT_ALC) end

function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,s.matfilter,1,1)
	-- Cannot be Link Summoned unless you control an "E.R.A" Equip Spell in your S/T Zone, and only once per turn
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_SPSUMMON_CONDITION)
	e0:SetValue(s.splimit)
	c:RegisterEffect(e0)
	-- ① If Special Summoned: add 1 "E.R.A" Equip Spell from GY to hand
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.thtg)
	e1:SetOperation(s.thop)
	c:RegisterEffect(e1)
	-- ② Opponent's turn (GY Quick Effect): return self to Extra Deck; equip 1 "E.R.A" Equip Spell from GY to 1 face-up female monster
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_EQUIP)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_GRAVE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.eqcon)
	e2:SetCost(s.eqcost)
	e2:SetTarget(s.eqtg)
	e2:SetOperation(s.eqop)
	c:RegisterEffect(e2)
	if not s.global_check then
		s.global_check=true
		local ge=Effect.CreateEffect(c)
		ge:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
		ge:SetCode(EVENT_SPSUMMON_SUCCESS)
		ge:SetOperation(s.checkop)
		Duel.RegisterEffect(ge,0)
	end
end

function s.checkop(e,tp,eg,ep,ev,re,r,rp)
	for tc in aux.Next(eg) do
		if tc:IsCode(id) and tc:IsSummonType(SUMMON_TYPE_LINK) then
			Duel.RegisterFlagEffect(tc:GetSummonPlayer(),LINK_ONCE_FLAG,RESET_PHASE+PHASE_END,0,1)
		end
	end
end

function s.matfilter(c)
	return isEra(c)
end

function s.eraeqfilter(c)
	return c:IsFaceup() and isEra(c) and c:IsType(TYPE_EQUIP)
end

function s.splimit(e,se,sp,st)
	if bit.band(st,SUMMON_TYPE_LINK)==SUMMON_TYPE_LINK then
		return Duel.GetFlagEffect(sp,LINK_ONCE_FLAG)==0
			and Duel.IsExistingMatchingCard(s.eraeqfilter,sp,LOCATION_SZONE,0,1,nil)
	end
	return true
end

function s.thfilter(c)
	return isEra(c) and c:IsType(TYPE_EQUIP) and c:IsAbleToHand()
end

function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_GRAVE)
end

function s.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end

function s.eqcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()~=tp
end

function s.eqcost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsAbleToExtraAsCost() end
	Duel.SendtoDeck(c,nil,SEQ_DECKSHUFFLE,REASON_COST)
end

function s.femtarget(c,eq)
	return c:IsFaceup() and Era.IsFemale(c) and eq:CheckEquipTarget(c)
end

function s.gyeqfilter(c,tp)
	return isEra(c) and c:IsType(TYPE_EQUIP) and not c:IsForbidden()
		and Duel.IsExistingMatchingCard(s.femtarget,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,c)
end

function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
			and Duel.IsExistingMatchingCard(s.gyeqfilter,tp,LOCATION_GRAVE,0,1,nil,tp)
	end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,tp,LOCATION_GRAVE)
end

function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local eq=Duel.SelectMatchingCard(tp,s.gyeqfilter,tp,LOCATION_GRAVE,0,1,1,nil,tp):GetFirst()
	if not eq then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local tc=Duel.SelectMatchingCard(tp,s.femtarget,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil,eq):GetFirst()
	if tc and Duel.Equip(tp,eq,tc) then
		Era.Trigger(e:GetHandler(),"equip",tc,150)
	end
end
