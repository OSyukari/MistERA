-- 59873 Arahime.alc (アラヒメ.alc)
local s,id=GetID()
local SET_DOT_ALC=SET_DOT_ALC or 0xe3b
local function isEra(c) return Era.IsEraCard(c) or c:IsSetCard(SET_DOT_ALC) end

function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,2,3,s.lcheck)
	-- Cannot be Link Summoned unless you control an "E.R.A" Equip Spell in your S/T Zone
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_SPSUMMON_CONDITION)
	e0:SetValue(s.splimit)
	c:RegisterEffect(e0)
	-- ① If Special Summoned: send 1 ".alc" card from Deck to GY
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.tgtg)
	e1:SetOperation(s.tgop)
	c:RegisterEffect(e1)
	-- ② Either Main Phase (Quick Effect): equip 1 "E.R.A" Equip Spell from GY to 1 face-up female monster
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_EQUIP)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.eqcon)
	e2:SetTarget(s.eqtg)
	e2:SetOperation(s.eqop)
	c:RegisterEffect(e2)
	-- ③ Gains 600 ATK for each "E.R.A" card in your S/T Zone
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetCode(EFFECT_UPDATE_ATTACK)
	e3:SetRange(LOCATION_MZONE)
	e3:SetValue(s.atkval)
	c:RegisterEffect(e3)
end

function s.lcheck(g,lc)
	return g:IsExists(isEra,1,nil)
end

function s.eraeqfilter(c)
	return c:IsFaceup() and isEra(c) and c:IsType(TYPE_EQUIP)
end

function s.splimit(e,se,sp,st)
	if bit.band(st,SUMMON_TYPE_LINK)==SUMMON_TYPE_LINK then
		return Duel.IsExistingMatchingCard(s.eraeqfilter,sp,LOCATION_SZONE,0,1,nil)
	end
	return true
end

function s.tgfilter(c)
	return c:IsSetCard(SET_DOT_ALC) and c:IsAbleToGrave()
end

function s.tgtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.tgfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
end

function s.tgop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.tgfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 then
		Duel.SendtoGrave(g,REASON_EFFECT)
	end
end

function s.eqcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsMainPhase()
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

function s.erastfilter(c)
	return c:IsFaceup() and isEra(c)
end

function s.atkval(e,c)
	return Duel.GetMatchingGroupCount(s.erastfilter,c:GetControler(),LOCATION_SZONE,0,nil)*600
end
