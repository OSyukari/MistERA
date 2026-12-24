-- Climax Magic Tri-Servants (59834)
-- JP 59834_絶頂魔導トライ・サーヴァンツ.ERB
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
	ep:SetCountLimit(1,id+300000,EFFECT_COUNT_CODE_OATH)
	ep:SetCondition(s.altcon)
	ep:SetTarget(s.alttg)
	ep:SetOperation(s.altop)
	ep:SetValue(SUMMON_TYPE_FUSION)
	c:RegisterEffect(ep)
	-- ①: When either player resolves an E.R.A Spell/Trap activated from hand, choose 1 of 3 effects (each HOPT)
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_CHAIN_SOLVED)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCondition(s.con)
	e1:SetTarget(s.tg)
	e1:SetOperation(s.op)
	c:RegisterEffect(e1)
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

function s.con(e,tp,eg,ep,ev,re,r,rp)
	return Era.ClimaxMagic.IsEraSTFromHand(re)
end
function s.gyfilter(c)
	return Era.ClimaxMagic.IsCopyableST(c,false) and c:IsAbleToGrave()
end
function s.tg(e,tp,eg,ep,ev,re,r,rp,chk)
	local b1=Duel.GetFlagEffect(tp,id)==0 and Duel.IsExistingMatchingCard(s.gyfilter,tp,LOCATION_DECK,0,1,nil)
	local b2=Duel.GetFlagEffect(tp,id+100000)==0 and Duel.IsExistingMatchingCard(Card.IsAbleToGrave,tp,0,LOCATION_EXTRA,1,nil)
	local b3=Duel.GetFlagEffect(tp,id+200000)==0
	if chk==0 then return b1 or b2 or b3 end
	local ops,vals={},{}
	if b1 then ops[#ops+1]=aux.Stringid(id,0); vals[#vals+1]=1 end
	if b2 then ops[#ops+1]=aux.Stringid(id,1); vals[#vals+1]=2 end
	if b3 then ops[#ops+1]=aux.Stringid(id,2); vals[#vals+1]=3 end
	local sel=vals[Duel.SelectOption(tp,table.unpack(ops))+1]
	e:SetLabel(sel)
	if sel==1 then
		Duel.RegisterFlagEffect(tp,id,RESET_PHASE+PHASE_END,0,1)
		e:SetCategory(CATEGORY_TOGRAVE)
		Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,tp,LOCATION_DECK)
	elseif sel==2 then
		Duel.RegisterFlagEffect(tp,id+100000,RESET_PHASE+PHASE_END,0,1)
		e:SetCategory(CATEGORY_TOGRAVE)
		Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,1-tp,LOCATION_EXTRA)
	else
		Duel.RegisterFlagEffect(tp,id+200000,RESET_PHASE+PHASE_END,0,1)
		e:SetCategory(CATEGORY_RECOVER)
		Duel.SetOperationInfo(0,CATEGORY_RECOVER,nil,0,tp,1500)
	end
end
function s.op(e,tp,eg,ep,ev,re,r,rp)
	local sel=e:GetLabel()
	local c=e:GetHandler()
	if sel==1 then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local tc=Duel.SelectMatchingCard(tp,s.gyfilter,tp,LOCATION_DECK,0,1,1,nil):GetFirst()
		if tc and Duel.SendtoGrave(tc,REASON_EFFECT)>0 and tc:IsLocation(LOCATION_GRAVE) then
			Era.ClimaxMagic.ApplySTEffect(tc,e,tp,eg,ep,ev,re,r,rp)
		end
	elseif sel==2 then
		local g=Duel.GetFieldGroup(tp,0,LOCATION_EXTRA)
		if #g==0 then return end
		Duel.ConfirmCards(tp,g)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
		local sg=g:FilterSelect(tp,Card.IsAbleToGrave,1,1,nil)
		if #sg>0 then Duel.SendtoGrave(sg,REASON_EFFECT) end
		Duel.ShuffleExtra(1-tp)
	else
		local trig=Era.ClimaxMagic.OwnerHasPenis(tp) and "heal_oral" or "heal_caress"
		Era.Trigger(c,trig,c,1,nil,tp)
		Duel.Recover(tp,1500,REASON_EFFECT)
	end
end
