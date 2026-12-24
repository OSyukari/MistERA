-- Climax Magic Love Doll Aruru (59836)
-- JP 59836_絶頂魔導人形アルル.ERB
local s,id=GetID()
local SET_CLIMAX_MAGIC=SET_CLIMAX_MAGIC or 0xe65

function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcFun2(c,aux.FilterBoolFunction(Card.IsSetCard,SET_CLIMAX_MAGIC),aux.FilterBoolFunction(Card.IsRace,RACE_SPELLCASTER),true)
	local ep=Effect.CreateEffect(c)
	ep:SetDescription(aux.Stringid(id,3))
	ep:SetType(EFFECT_TYPE_FIELD)
	ep:SetCode(EFFECT_SPSUMMON_PROC)
	ep:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	ep:SetRange(LOCATION_EXTRA)
	ep:SetCountLimit(1,id+200000,EFFECT_COUNT_CODE_OATH)
	ep:SetCondition(s.altcon)
	ep:SetTarget(s.alttg)
	ep:SetOperation(s.altop)
	ep:SetValue(SUMMON_TYPE_FUSION)
	c:RegisterEffect(ep)
	-- ①: On SS, equip 1 monster from opponent's Deck to this card as a Climax Magic Equip Spell
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_EQUIP)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.eqtg)
	e1:SetOperation(s.eqop)
	c:RegisterEffect(e1)
	-- ②: Negate effects of opponent's monsters whose original name matches a face-up monster card in opponent's S/T Zone
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_DISABLE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetTargetRange(0,LOCATION_MZONE)
	e2:SetTarget(s.distg)
	c:RegisterEffect(e2)
	local e2b=Effect.CreateEffect(c)
	e2b:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2b:SetCode(EVENT_CHAIN_SOLVING)
	e2b:SetRange(LOCATION_MZONE)
	e2b:SetCondition(s.discon)
	e2b:SetOperation(function(e,tp,eg,ep,ev) Duel.NegateEffect(ev) end)
	c:RegisterEffect(e2b)
	-- ③: During your End Phase in GY, discard 1 E.R.A card to SS self
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_GRAVE)
	e3:SetCountLimit(1,id+100000)
	e3:SetCondition(function(e,tp) return Duel.GetTurnPlayer()==tp end)
	e3:SetCost(s.spcost)
	e3:SetTarget(s.sptg)
	e3:SetOperation(s.spop)
	c:RegisterEffect(e3)
end

function s.altdis(c)
	return (c:IsSetCard(SET_CLIMAX_MAGIC) or Era.IsEraCard(c)) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsDiscardable()
end
function s.altmat(c)
	return c:IsFaceup() and c:IsOriginalType(TYPE_MONSTER) and c:IsReleasable()
end
function s.altpair(g,tp,sc)
	return #g==2 and g:IsExists(function(a) return a:IsSetCard(SET_CLIMAX_MAGIC) and g:IsExists(Card.IsRace,1,a,RACE_SPELLCASTER) end,1,nil)
		and Duel.GetLocationCountFromEx(tp,tp,g,sc)>0
end
function s.altcon(e,c)
	if not c then return true end
	local tp=c:GetControler()
	return Duel.IsExistingMatchingCard(s.altdis,tp,LOCATION_HAND,0,1,nil)
		and Duel.GetMatchingGroup(s.altmat,tp,LOCATION_ONFIELD,0,nil):CheckSubGroup(s.altpair,2,2,tp,c)
end
function s.alttg(e,tp,eg,ep,ev,re,r,rp,chk,c)
	local mg=Duel.GetMatchingGroup(s.altmat,tp,LOCATION_ONFIELD,0,nil)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local sg=mg:SelectSubGroup(tp,s.altpair,true,2,2,tp,c)
	if sg then
		sg:KeepAlive()
		e:SetLabelObject(sg)
		return true
	end
	return false
end
function s.altop(e,tp,eg,ep,ev,re,r,rp,c)
	local sg=e:GetLabelObject()
	if not sg then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DISCARD)
	local dg=Duel.SelectMatchingCard(tp,s.altdis,tp,LOCATION_HAND,0,1,1,nil)
	Duel.SendtoGrave(dg,REASON_COST+REASON_DISCARD)
	c:SetMaterial(sg)
	Duel.Release(sg,REASON_COST+REASON_FUSION+REASON_MATERIAL)
	sg:DeleteGroup()
end

function s.eqfilter(c)
	return c:IsType(TYPE_MONSTER) and not c:IsForbidden()
end
function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
			and Duel.IsExistingMatchingCard(s.eqfilter,tp,0,LOCATION_DECK,1,nil)
	end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,1,1-tp,LOCATION_DECK)
end
function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsFacedown() or Duel.GetLocationCount(tp,LOCATION_SZONE)<=0 then return end
	local g=Duel.GetFieldGroup(tp,0,LOCATION_DECK)
	if #g==0 then return end
	Duel.ConfirmCards(tp,g)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local tc=g:FilterSelect(tp,s.eqfilter,1,1,nil):GetFirst()
	Duel.ShuffleDeck(1-tp)
	if tc and Duel.Equip(tp,tc,c,true) then
		local e1=Effect.CreateEffect(c)
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_EQUIP_LIMIT)
		e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD)
		e1:SetValue(function(_,ec) return ec==c end)
		tc:RegisterEffect(e1)
		local e2=Effect.CreateEffect(c)
		e2:SetType(EFFECT_TYPE_SINGLE)
		e2:SetCode(EFFECT_ADD_SETCODE)
		e2:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
		e2:SetValue(SET_CLIMAX_MAGIC)
		e2:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e2)
		Era.Trigger(c,"equip",tc,1,nil,tp)
	end
end

function s.szmatch(sc,code)
	if not sc:IsFaceup() then return false end
	local orig=Era.OriginCode(sc)
	if orig>0 and orig==code then
		return sc:IsOriginalType(TYPE_MONSTER) or sc:IsCode(179813,159837)
	end
	return sc:IsOriginalType(TYPE_MONSTER) and sc:GetOriginalCode()==code
end
function s.distg(e,c)
	local tp=e:GetHandlerPlayer()
	local code=Era.OriginCode(c)
	return Duel.IsExistingMatchingCard(s.szmatch,tp,0,LOCATION_SZONE,1,nil,code)
end
function s.discon(e,tp,eg,ep,ev,re,r,rp)
	if rp~=1-tp or not re or not re:IsActiveType(TYPE_MONSTER) then return false end
	local code=Era.OriginCode(re:GetHandler())
	return Duel.IsExistingMatchingCard(s.szmatch,tp,0,LOCATION_SZONE,1,nil,code)
end

function s.cfilter(c)
	return (c:IsSetCard(SET_CLIMAX_MAGIC) or Era.IsEraCard(c)) and c:IsDiscardable()
end
function s.spcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.cfilter,tp,LOCATION_HAND,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DISCARD)
	local g=Duel.SelectMatchingCard(tp,s.cfilter,tp,LOCATION_HAND,0,1,1,nil)
	Duel.SendtoGrave(g,REASON_COST+REASON_DISCARD)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)
	end
end
